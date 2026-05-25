using CartPulse.Api.Authorization;
using CartPulse.Api.Services.Csv;
using CartPulse.Api.Services.Products;
using CartPulse.Shared.Dtos.Products;
using CartPulse.Shared.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CartPulse.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public sealed class ProductsController : ControllerBase
{
    private readonly IProductService _products;
    private readonly IProductCsvImporter _importer;

    public ProductsController(IProductService products, IProductCsvImporter importer)
    {
        _products = products;
        _importer = importer;
    }

    [HttpGet]
    public async Task<ActionResult<List<ProductResponse>>> List(
        [FromQuery] string? category,
        [FromQuery] int? take,
        [FromQuery] int? skip,
        CancellationToken ct)
    {
        return Ok(await _products.ListAsync(category, take, skip, ct));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ProductResponse>> Get(Guid id, CancellationToken ct)
    {
        var product = await _products.GetAsync(id, ct);
        if (product is null) return NotFound(new { error = "product_not_found" });
        return Ok(product);
    }

    [HttpPost]
    [RequireRole(UserRole.Admin)]
    public async Task<IActionResult> Create([FromBody] CreateProductRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);

        var result = await _products.CreateAsync(request, ct);
        return ToHttp(result, p => CreatedAtAction(nameof(Get), new { id = p.Id }, p));
    }

    [HttpPut("{id:guid}")]
    [RequireRole(UserRole.Admin)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateProductRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);

        var result = await _products.UpdateAsync(id, request, ct);
        return ToHttp(result);
    }

    [HttpDelete("{id:guid}")]
    [RequireRole(UserRole.Admin)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var result = await _products.DeleteAsync(id, ct);
        return ToHttp(result, _ => NoContent(), onSuccessNoBody: NoContent());
    }

    [HttpPost("import")]
    [RequireRole(UserRole.Admin)]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(8 * 1024 * 1024)]
    public async Task<ActionResult<ImportResult>> Import(IFormFile file, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
        {
            return BadRequest(new { error = "file_required", message = "Upload a CSV file under 'file' form field." });
        }

        await using var stream = file.OpenReadStream();
        var result = await _importer.ImportAsync(stream, ct);
        return Ok(result);
    }

    private IActionResult ToHttp(
        ProductOperationResult result,
        Func<ProductResponse, IActionResult>? onSuccess = null,
        IActionResult? onSuccessNoBody = null)
    {
        return result.Status switch
        {
            ProductOperationStatus.Success => result.Product is not null
                ? (onSuccess is not null ? onSuccess(result.Product) : Ok(result.Product))
                : (onSuccessNoBody ?? Ok()),
            ProductOperationStatus.NotFound => NotFound(new { error = result.ErrorCode, message = result.Message }),
            ProductOperationStatus.Conflict => Conflict(new { error = result.ErrorCode, message = result.Message }),
            ProductOperationStatus.Validation => BadRequest(new { error = result.ErrorCode, message = result.Message }),
            _ => StatusCode(StatusCodes.Status500InternalServerError)
        };
    }
}
