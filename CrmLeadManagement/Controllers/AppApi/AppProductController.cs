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

        var query = ProductDataScope.Products(_db, CurrentUser())
            .AsNoTracking()
            .Include(p => p.Plans)
            .ThenInclude(pl => pl.Pricings)
            .AsSplitQuery();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(p => p.Name.Contains(term) ||
                                     (p.ProductCode != null && p.ProductCode.Contains(term)) ||
                                     (p.Category != null && p.Category.Contains(term)) ||
                                     (p.PlanType != null && p.PlanType.Contains(term)) ||
                                     p.Plans.Any(pl => pl.PlanName.Contains(term) || pl.Description.Contains(term)) ||
                                     (p.ServiceType != null && p.ServiceType.Contains(term)) ||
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
            .Include(p => p.Plans)
            .ThenInclude(pl => pl.Pricings)
            .AsSplitQuery()
            .FirstOrDefaultAsync(p => p.Id == id);
        if (product == null) return NotFound(AppApiErrorResponse.Fail("Product not found."));

        return Ok(AppApiResponse<AppProductDto>.Ok(ToDto(product), "Product retrieved successfully."));
    }

    /// <summary>GET /api/v1/app/products/categories</summary>
    [HttpGet("categories")]
    public async Task<IActionResult> GetCategories()
    {
        if (!CanPerform("View")) return Forbidden("You do not have permission to view products.");
        var categories = await ProductLookupHelper.GetDynamicCategoriesAsync(_db, CurrentUser());
        return Ok(AppApiResponse<IReadOnlyList<string>>.Ok(categories, "Categories retrieved successfully."));
    }

    /// <summary>GET /api/v1/app/products/plans</summary>
    [HttpGet("plans")]
    public async Task<IActionResult> GetPlans()
    {
        if (!CanPerform("View")) return Forbidden("You do not have permission to view products.");
        var plans = await ProductLookupHelper.GetDynamicPlansAsync(_db, CurrentUser());
        return Ok(AppApiResponse<IReadOnlyList<string>>.Ok(plans, "Plans retrieved successfully."));
    }

    /// <summary>GET /api/v1/app/products/service-types</summary>
    [HttpGet("service-types")]
    public async Task<IActionResult> GetServiceTypes()
    {
        if (!CanPerform("View")) return Forbidden("You do not have permission to view products.");
        var serviceTypes = await ProductLookupHelper.GetDynamicServiceTypesAsync(_db, CurrentUser());
        return Ok(AppApiResponse<IReadOnlyList<string>>.Ok(serviceTypes, "Product service types retrieved successfully."));
    }

    /// <summary>GET /api/v1/app/products/taxes (CGST, IGST, SGST only)</summary>
    [HttpGet("taxes")]
    public async Task<IActionResult> GetTaxes()
    {
        if (!CanPerform("View")) return Forbidden("You do not have permission to view products.");
        var taxes = await ProductLookupHelper.GetDynamicProductTaxesAsync(_db, CurrentUser());
        return Ok(AppApiResponse<IReadOnlyList<TaxMaster>>.Ok(taxes, "Product taxes retrieved successfully."));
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
            .Include(p => p.Plans)
            .ThenInclude(pl => pl.Pricings)
            .AsSplitQuery()
            .FirstOrDefaultAsync(p => p.Id == id);
        if (product == null) return NotFound(AppApiErrorResponse.Fail("Product not found."));

        var imagePath = product.ImagePath;
        var pdfPath = product.PdfPath;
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
        PortfolioImageHelper.DeleteImage(_env, pdfPath);
        return Ok(AppApiResponse.Ok("Product deleted successfully."));
    }

    private async Task<IActionResult> CreateCoreAsync(AppProductInputModel? input)
    {
        if (!CanPerform("Create")) return Forbidden("You do not have permission to create products.");
        if (input == null) return BadRequest(AppApiErrorResponse.Fail("Request body is required."));
        if (string.IsNullOrWhiteSpace(input.Name))
            return BadRequest(AppApiErrorResponse.Fail("Product Name is required."));

        var user = CurrentUser();
        var (taxOk, taxError, resolvedTax) = await ProductLookupHelper.ResolveProductTaxAsync(
            _db, user, input.TaxId, input.TaxType, input.TaxRate);
        if (!taxOk) return BadRequest(AppApiErrorResponse.Fail(taxError ?? "Invalid tax selection."));

        var file = PortfolioImageHelper.PickFile(input.Image, input.File, Request);
        var imageError = PortfolioImageHelper.ValidateImage(file);
        if (imageError != null) return BadRequest(AppApiErrorResponse.Fail(imageError));

        var pdfFile = PortfolioImageHelper.PickPdfFile(input.PdfFile, input.Pdf, Request);
        var pdfError = PortfolioImageHelper.ValidatePdf(pdfFile);
        if (pdfError != null) return BadRequest(AppApiErrorResponse.Fail(pdfError));

        string? imagePath = file != null
            ? await PortfolioImageHelper.SaveImageAsync(_env, "products", file)
            : (string.IsNullOrWhiteSpace(input.ImagePath) ? null : input.ImagePath.Trim());
        string? pdfPath = pdfFile != null
            ? await PortfolioImageHelper.SavePdfAsync(_env, "products/pdfs", pdfFile)
            : (string.IsNullOrWhiteSpace(input.PdfPath) ? null : input.PdfPath.Trim());

        var planErrors = ProductLookupHelper.ValidatePlanItems(input.PlanItems, input.PlanDetailsJson);
        if (planErrors.Count > 0)
            return BadRequest(AppApiErrorResponse.Fail(planErrors[0].ErrorMessage));

        var categoryName = await ProductLookupHelper.EnsureCategoryAsync(_db, user, input.Category);
        var serviceTypeName = await ProductLookupHelper.EnsureServiceTypeAsync(_db, user, input.ServiceType);
        var product = new Product
        {
            AdminId = PermissionChecker.IsSuperAdmin(user) ? null : user?.GetEffectiveAdminId(),
            Name = input.Name.Trim(),
            Date = ProductLookupHelper.NormalizeProductDate(input.Date),
            Category = categoryName,
            ServiceType = serviceTypeName,
            ProductCode = string.IsNullOrWhiteSpace(input.ProductCode) ? null : input.ProductCode.Trim(),
            Description = (input.Description ?? "").Trim(),
            Features = CleanFeatures(input.Features ?? ""),
            Price = input.Price ?? 0m,
            Url = string.IsNullOrWhiteSpace(input.Url) ? null : input.Url.Trim(),
            ImagePath = imagePath,
            PdfPath = pdfPath,
            ShareToken = ProductLookupHelper.GenerateShareToken()
        };
        await ProductLookupHelper.SyncProductPlansAsync(_db, user, product, input.PlanItems, input.PlanDetailsJson, input.PlanType);
        ProductLookupHelper.ApplyTax(product, resolvedTax);
        _db.Products.Add(product);

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
        {
            _db.Entry(product).State = EntityState.Detached;
            if (file != null) PortfolioImageHelper.DeleteImage(_env, imagePath);
            if (pdfFile != null) PortfolioImageHelper.DeleteImage(_env, pdfPath);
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
            .Include(p => p.Plans)
            .ThenInclude(pl => pl.Pricings)
            .AsSplitQuery()
            .FirstOrDefaultAsync(p => p.Id == id);
        if (product == null) return NotFound(AppApiErrorResponse.Fail("Product not found."));

        var user = CurrentUser();
        if (input.TaxId.HasValue || !string.IsNullOrWhiteSpace(input.TaxType))
        {
            var (taxOk, taxError, resolvedTax) = await ProductLookupHelper.ResolveProductTaxAsync(
                _db, user, input.TaxId, input.TaxType, input.TaxRate);
            if (!taxOk) return BadRequest(AppApiErrorResponse.Fail(taxError ?? "Invalid tax selection."));
            ProductLookupHelper.ApplyTax(product, resolvedTax);
        }

        if (!string.IsNullOrWhiteSpace(input.Name))
            product.Name = input.Name.Trim();
        if (input.Date.HasValue)
            product.Date = ProductLookupHelper.NormalizeProductDate(input.Date);
        if (input.Category != null)
            product.Category = await ProductLookupHelper.EnsureCategoryAsync(_db, user, input.Category);
        if (input.PlanItems != null || input.PlanDetailsJson != null || input.PlanType != null)
        {
            var planErrors = ProductLookupHelper.ValidatePlanItems(input.PlanItems, input.PlanDetailsJson);
            if (planErrors.Count > 0)
                return BadRequest(AppApiErrorResponse.Fail(planErrors[0].ErrorMessage));

            await ProductLookupHelper.SyncProductPlansAsync(_db, user, product, input.PlanItems, input.PlanDetailsJson, input.PlanType);
        }
        if (input.ServiceType != null)
            product.ServiceType = await ProductLookupHelper.EnsureServiceTypeAsync(_db, user, input.ServiceType);
        if (input.ProductCode != null)
            product.ProductCode = string.IsNullOrWhiteSpace(input.ProductCode) ? null : input.ProductCode.Trim();
        if (input.Description != null)
            product.Description = input.Description.Trim();
        if (input.Features != null)
            product.Features = CleanFeatures(input.Features);
        if (input.Price.HasValue && input.Price.Value >= 0)
            product.Price = input.Price.Value;
        if (input.Url != null)
            product.Url = string.IsNullOrWhiteSpace(input.Url) ? null : input.Url.Trim();
        if (string.IsNullOrWhiteSpace(product.ShareToken))
            product.ShareToken = ProductLookupHelper.GenerateShareToken();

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

        var pdfFile = PortfolioImageHelper.PickPdfFile(input.PdfFile, input.Pdf, Request);
        if (pdfFile != null)
        {
            var pdfError = PortfolioImageHelper.ValidatePdf(pdfFile);
            if (pdfError != null) return BadRequest(AppApiErrorResponse.Fail(pdfError));

            PortfolioImageHelper.DeleteImage(_env, product.PdfPath);
            product.PdfPath = await PortfolioImageHelper.SavePdfAsync(_env, "products/pdfs", pdfFile);
        }
        else if (!string.IsNullOrWhiteSpace(input.PdfPath))
        {
            product.PdfPath = input.PdfPath.Trim();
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
        Date = p.Date,
        Category = p.Category,
        PlanType = p.PlanType,
        PlanDetailsJson = p.PlanDetailsJson,
        PlanItems = ProductLookupHelper.GetProductPlans(p),
        ServiceType = p.ServiceType,
        ProductCode = p.ProductCode,
        Description = p.Description,
        Features = p.Features,
        FeatureList = SplitFeatures(p.Features),
        Price = p.Price,
        TaxId = p.TaxId,
        TaxName = p.TaxName,
        TaxType = p.TaxType,
        TaxRate = p.TaxRate,
        TaxAmount = ProductLookupHelper.ComputeTaxAmount(p.Price, p.TaxRate),
        TotalPrice = ProductLookupHelper.ComputeTotalPrice(p.Price, p.TaxRate),
        Url = p.Url,
        ImagePath = p.ImagePath,
        ImageUrl = PortfolioImageHelper.ToImageUrl(Request, p.ImagePath),
        PdfPath = p.PdfPath,
        PdfUrl = PortfolioImageHelper.ToImageUrl(Request, p.PdfPath),
        ShareToken = p.ShareToken,
        ShareUrl = !string.IsNullOrWhiteSpace(p.ShareToken)
            ? $"{Request.Scheme}://{Request.Host}/Product/Share/{p.Id}?token={Uri.EscapeDataString(p.ShareToken)}"
            : null
    };
}

public class AppProductInputModel
{
    public string? Name { get; set; }
    public DateTime? Date { get; set; }
    public string? Category { get; set; }
    public string? PlanType { get; set; }
    public string? PlanDetailsJson { get; set; }
    public List<ProductPlanDetailItem>? PlanItems { get; set; }
    public string? ServiceType { get; set; }
    public string? ProductCode { get; set; }
    public string? Description { get; set; }
    public string? Features { get; set; }
    public decimal? Price { get; set; }
    public int? TaxId { get; set; }
    public string? TaxType { get; set; }
    public decimal? TaxRate { get; set; }
    public string? Url { get; set; }
    public string? ImagePath { get; set; }
    public string? PdfPath { get; set; }
    public IFormFile? Image { get; set; }
    public IFormFile? File { get; set; }
    public IFormFile? PdfFile { get; set; }
    public IFormFile? Pdf { get; set; }
}

public class AppProductDto
{
    public int Id { get; set; }
    public int? AdminId { get; set; }
    public string Name { get; set; } = "";
    public DateTime? Date { get; set; }
    public string? Category { get; set; }
    public string? PlanType { get; set; }
    public string? PlanDetailsJson { get; set; }
    public List<ProductPlanDetailItem>? PlanItems { get; set; }
    public string? ServiceType { get; set; }
    public string? ProductCode { get; set; }
    public string Description { get; set; } = "";
    public string Features { get; set; } = "";
    public List<string> FeatureList { get; set; } = new();
    public decimal Price { get; set; }
    public int? TaxId { get; set; }
    public string? TaxName { get; set; }
    public string? TaxType { get; set; }
    public decimal TaxRate { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal TotalPrice { get; set; }
    public string? Url { get; set; }
    public string? ImagePath { get; set; }
    public string? ImageUrl { get; set; }
    public string? PdfPath { get; set; }
    public string? PdfUrl { get; set; }
    public string? ShareToken { get; set; }
    public string? ShareUrl { get; set; }
}

public class AppProductListDto
{
    public List<AppProductDto> Items { get; set; } = new();
    public int Page { get; set; }
    public int PageSize { get; set; }
    public int TotalCount { get; set; }
    public int TotalPages { get; set; }
}
