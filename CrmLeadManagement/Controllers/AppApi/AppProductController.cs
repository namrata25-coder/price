using CrmLeadManagement.Models;
using CrmLeadManagement.Models.Dtos.App;
using CrmLeadManagement.Security;
using CrmLeadManagement.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CrmLeadManagement.Controllers.AppApi;

/// <summary>
/// Mobile/App JSON &amp; Multipart REST API for Portfolio Products.
/// Base route: /api/v1/app/products and /api/v1/app/product
/// </summary>
[ApiController]
[Route("api/v1/app/products")]
[Route("api/v1/app/product")]
[Produces("application/json")]
[Authorize(AuthenticationSchemes = CookieAuthenticationDefaults.AuthenticationScheme + "," + BearerTokenAuthenticationHandler.SchemeName)]
public class AppProductController : ControllerBase
{
    private const int MaxPageSize = 100;
    private readonly AppDbContext _db;
    private readonly ILogger<AppProductController> _logger;
    private readonly IWebHostEnvironment _env;

    public AppProductController(AppDbContext db, ILogger<AppProductController> logger, IWebHostEnvironment env)
    {
        _db = db;
        _logger = logger;
        _env = env;
    }

    /// <summary>GET /api/v1/app/products?search=crm&amp;page=1&amp;pageSize=20</summary>
    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        if (!CanPerform("View")) return Forbidden("You do not have permission to view products.");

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
        var products = await query.OrderByDescending(p => p.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        var result = new AppProductListDto
        {
            Items = products.Select(ToDto).ToList(),
            Page = page,
            PageSize = pageSize,
            TotalCount = totalCount,
            TotalPages = (int)Math.Ceiling(totalCount / (double)pageSize)
        };
        return Ok(AppApiResponse<AppProductListDto>.Ok(result, "Products retrieved successfully."));
    }

    /// <summary>GET /api/v1/app/products/5</summary>
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        if (!CanPerform("View")) return Forbidden("You do not have permission to view products.");
        var product = await ProductDataScope.Products(_db, CurrentUser())
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == id);
        if (product == null) return NotFound(AppApiErrorResponse.Fail("Product not found."));

        return Ok(AppApiResponse<AppProductDto>.Ok(ToDto(product), "Product retrieved successfully."));
    }

    /// <summary>POST /api/v1/app/products (multipart/form-data with image upload)</summary>
    [HttpPost]
    [Consumes("multipart/form-data")]
    public Task<IActionResult> CreateFromForm([FromForm] AppProductInputModel? input) => CreateCoreAsync(input);

    /// <summary>POST /api/v1/app/products (application/json)</summary>
    [HttpPost]
    [Consumes("application/json")]
    public Task<IActionResult> CreateFromJson([FromBody] AppProductInputModel? input) => CreateCoreAsync(input);

    /// <summary>PUT /api/v1/app/products/5 (multipart/form-data with optional image upload)</summary>
    [HttpPut("{id:int}")]
    [Consumes("multipart/form-data")]
    public Task<IActionResult> UpdateFromForm(int id, [FromForm] AppProductInputModel? input) => UpdateCoreAsync(id, input);

    /// <summary>PUT /api/v1/app/products/5 (application/json)</summary>
    [HttpPut("{id:int}")]
    [Consumes("application/json")]
    public Task<IActionResult> UpdateFromJson(int id, [FromBody] AppProductInputModel? input) => UpdateCoreAsync(id, input);

    /// <summary>DELETE /api/v1/app/products/5</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        if (!CanPerform("Delete")) return Forbidden("You do not have permission to delete products.");
        var product = await ProductDataScope.EditableProducts(_db, CurrentUser())
            .FirstOrDefaultAsync(p => p.Id == id);
        if (product == null) return NotFound(AppApiErrorResponse.Fail("Product not found."));

        var imagePath = product.ImagePath;
        _db.Products.Remove(product);

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
        {
            _logger.LogError(ex, "App API: failed to delete product {ProductId}", id);
            _db.Entry(product).State = EntityState.Unchanged;
            return SaveFailure("Product could not be deleted.");
        }

        PortfolioImageHelper.DeleteImage(_env, imagePath);
        return Ok(AppApiResponse.Ok("Product deleted successfully."));
    }

    private async Task<IActionResult> CreateCoreAsync(AppProductInputModel? input)
    {
        if (!CanPerform("Create")) return Forbidden("You do not have permission to create products.");
        if (input == null) return BadRequest(AppApiErrorResponse.Fail("Request body is required."));
        if (string.IsNullOrWhiteSpace(input.Name))
            return BadRequest(AppApiErrorResponse.Fail("Product Name is required."));

        var file = PortfolioImageHelper.PickFile(input.Image, input.File, Request);
        var imageError = PortfolioImageHelper.ValidateImage(file);
        if (imageError != null) return BadRequest(AppApiErrorResponse.Fail(imageError));

        string? imagePath = file != null
            ? await PortfolioImageHelper.SaveImageAsync(_env, "products", file)
            : (string.IsNullOrWhiteSpace(input.ImagePath) ? null : input.ImagePath.Trim());

        var user = CurrentUser();
        var product = new Product
        {
            AdminId = PermissionChecker.IsSuperAdmin(user) ? null : user?.GetEffectiveAdminId(),
            Name = input.Name.Trim(),
            Description = (input.Description ?? "").Trim(),
            Features = CleanFeatures(input.Features ?? ""),
            Price = input.Price ?? 0m,
            Url = string.IsNullOrWhiteSpace(input.Url) ? null : input.Url.Trim(),
            ImagePath = imagePath
        };
        _db.Products.Add(product);

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
        {
            _db.Entry(product).State = EntityState.Detached;
            if (file != null) PortfolioImageHelper.DeleteImage(_env, imagePath);
            _logger.LogError(ex, "App API: failed to save new product '{Name}'", product.Name);
            return SaveFailure("Product could not be saved to the database.");
        }

        return CreatedAtAction(nameof(GetById), new { id = product.Id },
            AppApiResponse<AppProductDto>.Ok(ToDto(product), "Product created successfully."));
    }

    private async Task<IActionResult> UpdateCoreAsync(int id, AppProductInputModel? input)
    {
        if (!CanPerform("Edit")) return Forbidden("You do not have permission to update products.");
        if (input == null) return BadRequest(AppApiErrorResponse.Fail("Request body is required."));

        var product = await ProductDataScope.EditableProducts(_db, CurrentUser())
            .FirstOrDefaultAsync(p => p.Id == id);
        if (product == null) return NotFound(AppApiErrorResponse.Fail("Product not found."));

        if (!string.IsNullOrWhiteSpace(input.Name))
            product.Name = input.Name.Trim();
        if (input.Description != null)
            product.Description = input.Description.Trim();
        if (input.Features != null)
            product.Features = CleanFeatures(input.Features);
        if (input.Price.HasValue && input.Price.Value >= 0)
            product.Price = input.Price.Value;
        if (input.Url != null)
            product.Url = string.IsNullOrWhiteSpace(input.Url) ? null : input.Url.Trim();

        var file = PortfolioImageHelper.PickFile(input.Image, input.File, Request);
        if (file != null)
        {
            var imageError = PortfolioImageHelper.ValidateImage(file);
            if (imageError != null) return BadRequest(AppApiErrorResponse.Fail(imageError));

            PortfolioImageHelper.DeleteImage(_env, product.ImagePath);
            product.ImagePath = await PortfolioImageHelper.SaveImageAsync(_env, "products", file);
        }
        else if (!string.IsNullOrWhiteSpace(input.ImagePath))
        {
            product.ImagePath = input.ImagePath.Trim();
        }

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
        {
            _logger.LogError(ex, "App API: failed to update product {ProductId}", id);
            await _db.Entry(product).ReloadAsync();
            return SaveFailure("Product changes could not be saved to the database.");
        }

        return Ok(AppApiResponse<AppProductDto>.Ok(ToDto(product), "Product updated successfully."));
    }

    private UserRoleEntry? CurrentUser() => PermissionChecker.GetCurrentUser(_db, User);

    private bool CanPerform(string action) =>
        PermissionChecker.CanPerformAction(_db, User, "Product", action);

    private IActionResult Forbidden(string message) =>
        StatusCode(StatusCodes.Status403Forbidden, AppApiErrorResponse.Fail(message));

    private IActionResult SaveFailure(string message) =>
        StatusCode(StatusCodes.Status500InternalServerError, AppApiErrorResponse.Fail(message));

    private static string CleanFeatures(string features) =>
        string.Join("\n", SplitFeatures(features));

    private static List<string> SplitFeatures(string? features) =>
        (features ?? "")
            .Split('\n')
            .Select(f => f.Trim())
            .Where(f => f.Length > 0)
            .Distinct()
            .ToList();

    private AppProductDto ToDto(Product p) => new()
    {
        Id = p.Id,
        AdminId = p.AdminId,
        Name = p.Name,
        Description = p.Description,
        Features = p.Features,
        FeatureList = SplitFeatures(p.Features),
        Price = p.Price,
        Url = p.Url,
        ImagePath = p.ImagePath,
        ImageUrl = PortfolioImageHelper.ToImageUrl(Request, p.ImagePath)
    };
}

public class AppProductInputModel
{
    public string? Name { get; set; }
    public string? Description { get; set; }
    public string? Features { get; set; }
    public decimal? Price { get; set; }
    public string? Url { get; set; }
    public string? ImagePath { get; set; }
    public IFormFile? Image { get; set; }
    public IFormFile? File { get; set; }
}

public class AppProductDto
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
    public string? ImageUrl { get; set; }
}

public class AppProductListDto
{
    public List<AppProductDto> Items { get; set; } = new();
    public int Page { get; set; }
    public int PageSize { get; set; }
    public int TotalCount { get; set; }
    public int TotalPages { get; set; }
}
