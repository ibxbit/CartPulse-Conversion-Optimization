using CartPulse.Api.Data;
using CartPulse.Api.Models;
using CartPulse.Shared.Dtos.Products;
using Microsoft.EntityFrameworkCore;

namespace CartPulse.Api.Services.Products;

public enum ProductOperationStatus
{
    Success = 0,
    NotFound = 1,
    Conflict = 2,
    Validation = 3
}

public sealed record ProductOperationResult(
    ProductOperationStatus Status,
    string? ErrorCode = null,
    string? Message = null,
    ProductResponse? Product = null);

public interface IProductService
{
    Task<List<ProductResponse>> ListAsync(string? category, int? take, int? skip, CancellationToken ct);
    Task<ProductResponse?> GetAsync(Guid id, CancellationToken ct);
    Task<ProductOperationResult> CreateAsync(CreateProductRequest request, CancellationToken ct);
    Task<ProductOperationResult> UpdateAsync(Guid id, UpdateProductRequest request, CancellationToken ct);
    Task<ProductOperationResult> DeleteAsync(Guid id, CancellationToken ct);
}

public sealed class ProductService : IProductService
{
    private const int DefaultPageSize = 200;
    private const int MaxPageSize = 1000;

    private readonly AppDbContext _db;

    public ProductService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<List<ProductResponse>> ListAsync(string? category, int? take, int? skip, CancellationToken ct)
    {
        var query = _db.Products.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(category))
        {
            query = query.Where(p => p.Category == category);
        }

        var pageSize = Math.Clamp(take ?? DefaultPageSize, 1, MaxPageSize);
        var offset = Math.Max(0, skip ?? 0);

        return await query
            .OrderBy(p => p.Sku)
            .Skip(offset)
            .Take(pageSize)
            .Select(p => Map(p))
            .ToListAsync(ct);
    }

    public async Task<ProductResponse?> GetAsync(Guid id, CancellationToken ct)
    {
        var product = await _db.Products.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct);
        return product is null ? null : Map(product);
    }

    public async Task<ProductOperationResult> CreateAsync(CreateProductRequest request, CancellationToken ct)
    {
        var sku = request.Sku.Trim();
        var existing = await _db.Products.AnyAsync(p => p.Sku == sku, ct);
        if (existing)
        {
            return new ProductOperationResult(
                ProductOperationStatus.Conflict,
                "sku_taken",
                $"A product with SKU '{sku}' already exists.");
        }

        var nowUtc = DateTime.UtcNow;
        var product = new Product
        {
            Sku = sku,
            Name = request.Name.Trim(),
            Category = request.Category.Trim(),
            PriceUsd = request.PriceUsd,
            StockQuantity = request.StockQuantity,
            MarginPercent = request.MarginPercent,
            AbandonmentRate = 0m,
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc
        };

        _db.Products.Add(product);
        await _db.SaveChangesAsync(ct);

        return new ProductOperationResult(ProductOperationStatus.Success, Product: Map(product));
    }

    public async Task<ProductOperationResult> UpdateAsync(Guid id, UpdateProductRequest request, CancellationToken ct)
    {
        var product = await _db.Products.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (product is null)
        {
            return new ProductOperationResult(ProductOperationStatus.NotFound, "product_not_found");
        }

        product.Name = request.Name.Trim();
        product.Category = request.Category.Trim();
        product.PriceUsd = request.PriceUsd;
        product.StockQuantity = request.StockQuantity;
        product.MarginPercent = request.MarginPercent;
        product.UpdatedAtUtc = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);
        return new ProductOperationResult(ProductOperationStatus.Success, Product: Map(product));
    }

    public async Task<ProductOperationResult> DeleteAsync(Guid id, CancellationToken ct)
    {
        var product = await _db.Products.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (product is null)
        {
            return new ProductOperationResult(ProductOperationStatus.NotFound, "product_not_found");
        }

        _db.Products.Remove(product);
        await _db.SaveChangesAsync(ct);
        return new ProductOperationResult(ProductOperationStatus.Success);
    }

    internal static ProductResponse Map(Product p) => new()
    {
        Id = p.Id,
        Sku = p.Sku,
        Name = p.Name,
        Category = p.Category,
        PriceUsd = p.PriceUsd,
        StockQuantity = p.StockQuantity,
        MarginPercent = p.MarginPercent,
        AbandonmentRate = p.AbandonmentRate,
        CreatedAtUtc = p.CreatedAtUtc,
        UpdatedAtUtc = p.UpdatedAtUtc
    };
}
