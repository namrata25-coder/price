using CrmLeadManagement.Models;
using CrmLeadManagement.Security;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CrmLeadManagement.Controllers.Api;

/// <summary>
/// JSON REST API for Portfolio Products.
/// Base route: /api/products
/// Supports both Cookie and Bearer Token authentication.
/// </summary>
[ApiController]
[Route("api/products")]
[Route("api/product")]
[Produces("application/json")]
[Authorize(AuthenticationSchemes = CookieAuthenticationDefaults.AuthenticationScheme + "," + BearerTokenAuthenticationHandler.SchemeName)]
public class ProductsApiController : ControllerBase
{
    private const int DefaultPageSize = 20;
    private const int MaxPageSize = 100;
    private static readonly string[] AllowedImageExtensions = { ".jpg", ".jpeg", ".png", ".webp" };
    private const long MaxImageSize = 2 * 1024 * 1024; // 2 MB

    private readonly AppDbContext _db;
    private readonly ILogger<ProductsApiController> _logger;
    private readonly IWebHostEnvironment _env;

    public ProductsApiController(AppDbContext db, ILogger<ProductsApiController> logger, IWebHostEnvironment env)
    {
        _db = db;
        _logger = logger;
        _env = env;
    }

    /// <summary>
    /// GET /api/products?search=crm&page=1&pageSize=20
    /// Returns the paginated list of products for the current tenant.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = DefaultPageSize)
    {
        try
        {
            if (!HasPermission("View"))
                return Forbid();

            page = Math.Max(page, 1);
            pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

            var query = ProductDataScope.Products(_db, CurrentUser()).AsNoTracking();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                query = query.Where(p => p.Name.Contains(term) ||
                                         p.Description.Contains(term) ||
                                         p.Features.Contains(term));
            }

            var totalCount = await query.CountAsync();
            var totalPages = (int)Math.Ceiling(totalCount / (double)pageSize);

            var products = await query.OrderByDescending(p => p.Id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            var dtos = products.Select(ToDto).ToList();

            return Ok(new
            {
                success = true,
                message = "Products retrieved successfully.",
                totalCount,
                page,
                pageSize,
                totalPages,
                data = dtos
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "GET /api/products failed");
            return StatusCode(500, new { success = false, message = "Failed to retrieve products", error = ex.Message });
        }
    }

    /// <summary>
    /// GET /api/products/{id}
    /// Returns a single product by ID.
    /// </summary>
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        try
        {
            if (!HasPermission("View"))
                return Forbid();

            var product = await FindProduct(id);
            if (product == null)
                return NotFound(new { success = false, message = $"Product with ID {id} not found." });

            return Ok(new
            {
                success = true,
                message = "Product details retrieved.",
                data = ToDto(product)
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "GET /api/products/{Id} failed", id);
            return StatusCode(500, new { success = false, message = "Failed to retrieve product", error = ex.Message });
        }
    }

    /// <summary>
    /// POST /api/products
    /// Creates a new product for the current tenant.
    /// Supports JSON body or multipart/form-data (with file upload).
    /// </summary>
    [HttpPost]
    [Consumes("application/json", "multipart/form-data")]
    public async Task<IActionResult> Create([FromForm] ProductApiRequestModel? formModel, [FromBody] ProductApiRequestModel? jsonModel)
    {
        try
        {
            if (!HasPermission("Create"))
                return Forbid();

            var model = formModel ?? jsonModel;
            if (model == null || string.IsNullOrWhiteSpace(model.Name))
            {
                return BadRequest(new { success = false, message = "Product Name is required." });
            }

            string? imagePath = model.ImagePath;
            if (model.Image is { Length: > 0 })
            {
                var imageError = ValidateImage(model.Image);
                if (imageError != null)
                {
                    return BadRequest(new { success = false, message = imageError });
                }
                imagePath = await SaveImageAsync(model.Image);
            }

            var user = CurrentUser();
            var product = new Product
            {
                AdminId = PermissionChecker.IsSuperAdmin(user) ? null : user?.GetEffectiveAdminId(),
                Name = model.Name.Trim(),
                Description = (model.Description ?? "").Trim(),
                Features = CleanFeatures(model.Features ?? ""),
                Price = model.Price,
                Url = NormalizeUrl(model.Url),
                ImagePath = imagePath
            };

            _db.Products.Add(product);
            await _db.SaveChangesAsync();

            return StatusCode(201, new
            {
                success = true,
                message = "Product created successfully.",
                data = ToDto(product)
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "POST /api/products failed");
            return StatusCode(500, new { success = false, message = "Failed to create product", error = ex.Message });
        }
    }

    /// <summary>
    /// PUT /api/products/{id}
    /// Updates an existing product.
    /// </summary>
    [HttpPut("{id:int}")]
    [Consumes("application/json", "multipart/form-data")]
    public async Task<IActionResult> Update(int id, [FromForm] ProductApiRequestModel? formModel, [FromBody] ProductApiRequestModel? jsonModel)
    {
        try
        {
            if (!HasPermission("Edit"))
                return Forbid();

            var product = await FindEditableProduct(id);
            if (product == null)
                return NotFound(new { success = false, message = $"Product with ID {id} not found." });

            var model = formModel ?? jsonModel;
            if (model == null)
                return BadRequest(new { success = false, message = "Invalid product update payload." });

            if (!string.IsNullOrWhiteSpace(model.Name))
                product.Name = model.Name.Trim();

            if (model.Description != null)
                product.Description = model.Description.Trim();

            if (model.Features != null)
                product.Features = CleanFeatures(model.Features);

            if (model.Price >= 0)
                product.Price = model.Price;

            if (model.Url != null)
                product.Url = NormalizeUrl(model.Url);

            if (model.Image is { Length: > 0 })
            {
                var imageError = ValidateImage(model.Image);
                if (imageError != null)
                    return BadRequest(new { success = false, message = imageError });

                DeleteImage(product.ImagePath);
                product.ImagePath = await SaveImageAsync(model.Image);
            }
            else if (!string.IsNullOrWhiteSpace(model.ImagePath))
            {
                product.ImagePath = model.ImagePath.Trim();
            }

            await _db.SaveChangesAsync();

            return Ok(new
            {
                success = true,
                message = "Product updated successfully.",
                data = ToDto(product)
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "PUT /api/products/{Id} failed", id);
            return StatusCode(500, new { success = false, message = "Failed to update product", error = ex.Message });
        }
    }

    /// <summary>
    /// DELETE /api/products/{id}
    /// Deletes a product.
    /// </summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        try
        {
            if (!HasPermission("Delete"))
                return Forbid();

            var product = await FindEditableProduct(id);
            if (product == null)
                return NotFound(new { success = false, message = $"Product with ID {id} not found." });

            var imagePath = product.ImagePath;
            _db.Products.Remove(product);
            await _db.SaveChangesAsync();

            DeleteImage(imagePath);

            return Ok(new
            {
                success = true,
                message = "Product deleted successfully."
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "DELETE /api/products/{Id} failed", id);
            return StatusCode(500, new { success = false, message = "Failed to delete product", error = ex.Message });
        }
    }

    // ─── Helper Methods ───

    private UserRoleEntry? CurrentUser() => PermissionChecker.GetCurrentUser(_db, User);

    private bool HasPermission(string action) =>
        PermissionChecker.CanPerformAction(_db, User, "Product", action);

    private async Task<Product?> FindProduct(int id) =>
        await ProductDataScope.Products(_db, CurrentUser()).FirstOrDefaultAsync(p => p.Id == id);

    private async Task<Product?> FindEditableProduct(int id) =>
        await ProductDataScope.EditableProducts(_db, CurrentUser()).FirstOrDefaultAsync(p => p.Id == id);

    private static string? NormalizeUrl(string? url) =>
        string.IsNullOrWhiteSpace(url) ? null : url.Trim();

    private static string CleanFeatures(string features) =>
        string.Join("\n", SplitFeatures(features));

    private static List<string> SplitFeatures(string? features) =>
        (features ?? "")
            .Split('\n')
            .Select(f => f.Trim())
            .Where(f => f.Length > 0)
            .Distinct()
            .ToList();

    private static ProductResponseDto ToDto(Product p) => new()
    {
        Id = p.Id,
        AdminId = p.AdminId,
        Name = p.Name,
        Description = p.Description,
        Features = p.Features,
        FeatureList = SplitFeatures(p.Features),
        Price = p.Price,
        Url = p.Url,
        ImagePath = p.ImagePath
    };

    private static string? ValidateImage(IFormFile? file)
    {
        if (file == null || file.Length == 0) return null;
        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!AllowedImageExtensions.Contains(ext))
            return "Only JPG, PNG or WEBP images are allowed.";
        if (file.Length > MaxImageSize)
            return "Image size must be under 2 MB.";
        return null;
    }

    private async Task<string> SaveImageAsync(IFormFile file)
    {
        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        var fileName = $"{Guid.NewGuid():N}{ext}";
        var folder = Path.Combine(_env.WebRootPath, "uploads", "products");
        Directory.CreateDirectory(folder);

        await using var stream = new FileStream(Path.Combine(folder, fileName), FileMode.Create);
        await file.CopyToAsync(stream);

        return $"/uploads/products/{fileName}";
    }

    private void DeleteImage(string? imagePath)
    {
        if (string.IsNullOrWhiteSpace(imagePath)) return;
        var fullPath = Path.Combine(_env.WebRootPath,
            imagePath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
        if (System.IO.File.Exists(fullPath)) System.IO.File.Delete(fullPath);
    }
}

public class ProductApiRequestModel
{
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public string? Features { get; set; }
    public decimal Price { get; set; }
    public string? Url { get; set; }
    public string? ImagePath { get; set; }
    public IFormFile? Image { get; set; }
}

public class ProductResponseDto
{
    public int Id { get; set; }
    public int? AdminId { get; set; }
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Features { get; set; } = "";
    public List<string> FeatureList { get; set; } = new();
    public decimal Price { get; set; }
    public string? Url { get; set; }
    public string? ImagePath { get; set; }
}
