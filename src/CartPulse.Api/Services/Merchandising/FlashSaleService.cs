using System.Text.Json;
using CartPulse.Api.Data;
using CartPulse.Api.Models;
using CartPulse.Api.Services.Versioning;
using CartPulse.Shared.Dtos.Merchandising;
using Microsoft.EntityFrameworkCore;

namespace CartPulse.Api.Services.Merchandising;

public interface IFlashSaleService
{
    Task<List<FlashSaleResponse>> ListAsync(Guid? campaignId, bool activeOnly, CancellationToken ct);
    Task<FlashSaleResponse?> GetAsync(Guid id, CancellationToken ct);
    Task<MerchResult<FlashSaleResponse>> CreateAsync(CreateFlashSaleRequest request, Guid? actorId, CancellationToken ct);
    Task<MerchResult<FlashSaleResponse>> UpdateAsync(Guid id, UpdateFlashSaleRequest request, Guid? actorId, CancellationToken ct);
    Task<MerchResult<FlashSaleResponse>> DeleteAsync(Guid id, Guid? actorId, CancellationToken ct);
}

public sealed class FlashSaleService : IFlashSaleService
{
    public const string EntityType = "FlashSale";

    private readonly AppDbContext _db;
    private readonly IConfigVersionService _versions;

    public FlashSaleService(AppDbContext db, IConfigVersionService versions)
    {
        _db = db;
        _versions = versions;
    }

    public async Task<List<FlashSaleResponse>> ListAsync(Guid? campaignId, bool activeOnly, CancellationToken ct)
    {
        var nowUtc = DateTime.UtcNow;
        var q = _db.FlashSales.AsNoTracking().Include(f => f.Product).AsQueryable();
        if (campaignId.HasValue) q = q.Where(f => f.CampaignId == campaignId.Value);
        if (activeOnly) q = q.Where(f => f.StartUtc <= nowUtc && f.EndUtc >= nowUtc);
        var rows = await q.OrderBy(f => f.StartUtc).ToListAsync(ct);
        return rows.Select(Map).ToList();
    }

    public async Task<FlashSaleResponse?> GetAsync(Guid id, CancellationToken ct)
    {
        var sale = await _db.FlashSales.AsNoTracking().Include(f => f.Product).FirstOrDefaultAsync(f => f.Id == id, ct);
        return sale is null ? null : Map(sale);
    }

    public async Task<MerchResult<FlashSaleResponse>> CreateAsync(CreateFlashSaleRequest request, Guid? actorId, CancellationToken ct)
    {
        if (request.EndUtc <= request.StartUtc)
        {
            return new MerchResult<FlashSaleResponse>(MerchStatus.Validation, "invalid_window", "EndUtc must be greater than StartUtc.");
        }
        if (!await _db.Campaigns.AnyAsync(c => c.Id == request.CampaignId, ct))
        {
            return new MerchResult<FlashSaleResponse>(MerchStatus.NotFound, "campaign_not_found");
        }

        var product = await _db.Products.FirstOrDefaultAsync(p => p.Id == request.ProductId, ct);
        if (product is null)
        {
            return new MerchResult<FlashSaleResponse>(MerchStatus.NotFound, "product_not_found");
        }
        if (await _db.FlashSales.AnyAsync(f => f.CampaignId == request.CampaignId && f.ProductId == request.ProductId, ct))
        {
            return new MerchResult<FlashSaleResponse>(MerchStatus.Conflict, "flash_sale_exists",
                "A flash sale already exists for this campaign + product.");
        }
        if (request.ReservedStockQuantity > product.StockQuantity)
        {
            return new MerchResult<FlashSaleResponse>(MerchStatus.Validation, "insufficient_stock",
                $"Cannot reserve {request.ReservedStockQuantity}; only {product.StockQuantity} available.");
        }

        product.StockQuantity -= request.ReservedStockQuantity;
        product.UpdatedAtUtc = DateTime.UtcNow;

        var sale = new FlashSale
        {
            CampaignId = request.CampaignId,
            ProductId = request.ProductId,
            ReservedStockQuantity = request.ReservedStockQuantity,
            SalePriceUsd = request.SalePriceUsd,
            StartUtc = ToUtc(request.StartUtc),
            EndUtc = ToUtc(request.EndUtc),
            CreatedAtUtc = DateTime.UtcNow
        };
        _db.FlashSales.Add(sale);
        await _db.SaveChangesAsync(ct);
        await _versions.SnapshotAsync(EntityType, sale.Id.ToString(), Serialize(sale), actorId, "create", ct);

        sale.Product = product;
        return new MerchResult<FlashSaleResponse>(MerchStatus.Success, Payload: Map(sale));
    }

    public async Task<MerchResult<FlashSaleResponse>> UpdateAsync(Guid id, UpdateFlashSaleRequest request, Guid? actorId, CancellationToken ct)
    {
        if (request.EndUtc <= request.StartUtc)
        {
            return new MerchResult<FlashSaleResponse>(MerchStatus.Validation, "invalid_window", "EndUtc must be greater than StartUtc.");
        }

        var sale = await _db.FlashSales.Include(f => f.Product).FirstOrDefaultAsync(f => f.Id == id, ct);
        if (sale is null) return new MerchResult<FlashSaleResponse>(MerchStatus.NotFound, "flash_sale_not_found");

        var delta = request.ReservedStockQuantity - sale.ReservedStockQuantity;
        if (delta > 0 && delta > sale.Product.StockQuantity)
        {
            return new MerchResult<FlashSaleResponse>(MerchStatus.Validation, "insufficient_stock",
                $"Cannot reserve additional {delta}; only {sale.Product.StockQuantity} available.");
        }
        sale.Product.StockQuantity -= delta;
        sale.Product.UpdatedAtUtc = DateTime.UtcNow;

        sale.ReservedStockQuantity = request.ReservedStockQuantity;
        sale.SalePriceUsd = request.SalePriceUsd;
        sale.StartUtc = ToUtc(request.StartUtc);
        sale.EndUtc = ToUtc(request.EndUtc);

        await _db.SaveChangesAsync(ct);
        await _versions.SnapshotAsync(EntityType, sale.Id.ToString(), Serialize(sale), actorId, "update", ct);
        return new MerchResult<FlashSaleResponse>(MerchStatus.Success, Payload: Map(sale));
    }

    public async Task<MerchResult<FlashSaleResponse>> DeleteAsync(Guid id, Guid? actorId, CancellationToken ct)
    {
        var sale = await _db.FlashSales.Include(f => f.Product).FirstOrDefaultAsync(f => f.Id == id, ct);
        if (sale is null) return new MerchResult<FlashSaleResponse>(MerchStatus.NotFound, "flash_sale_not_found");

        // Return reserved stock to the product.
        sale.Product.StockQuantity += sale.ReservedStockQuantity;
        sale.Product.UpdatedAtUtc = DateTime.UtcNow;

        var snapshot = Serialize(sale);
        _db.FlashSales.Remove(sale);
        await _db.SaveChangesAsync(ct);
        await _versions.SnapshotAsync(EntityType, id.ToString(), snapshot, actorId, "delete", ct);
        return new MerchResult<FlashSaleResponse>(MerchStatus.Success);
    }

    internal static FlashSaleResponse Map(FlashSale f) => new()
    {
        Id = f.Id,
        CampaignId = f.CampaignId,
        ProductId = f.ProductId,
        ProductSku = f.Product?.Sku ?? string.Empty,
        ReservedStockQuantity = f.ReservedStockQuantity,
        SalePriceUsd = f.SalePriceUsd,
        StartUtc = f.StartUtc,
        EndUtc = f.EndUtc,
        CreatedAtUtc = f.CreatedAtUtc
    };

    internal static string Serialize(FlashSale f) => JsonSerializer.Serialize(new
    {
        f.Id, f.CampaignId, f.ProductId, f.ReservedStockQuantity, f.SalePriceUsd, f.StartUtc, f.EndUtc
    });

    internal static DateTime ToUtc(DateTime input) => input.Kind switch
    {
        DateTimeKind.Utc => input,
        DateTimeKind.Local => input.ToUniversalTime(),
        _ => DateTime.SpecifyKind(input, DateTimeKind.Utc)
    };
}
