using CrmLeadManagement.Models;
using CrmLeadManagement.Security;
using CrmLeadManagement.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CrmLeadManagement.Controllers.Api;

/// <summary>
/// JSON &amp; Multipart REST API for Portfolio Products.
/// Base route: /api/products and /api/product
/// Supports GET, POST (multipart/form-data &amp; JSON), PUT (multipart/form-data &amp; JSON), DELETE.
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
    /// GET /api/products?search=crm&amp;page=1&amp;pageSize=20
    /// Returns the paginated list of products including ImagePath and ImageUrl.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] string? search = null,
        [FromQuery] int? industryId = null,
        [FromQuery] int? categoryId = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = DefaultPageSize)
    {
        try
        {
            if (!HasPermission("View"))
                return Forbid();

            page = Math.Max(page, 1);
            pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

            var user = CurrentUser();
            var query = ProductDataScope.Products(_db, user)
                .AsNoTracking()
                .Include(p => p.Plans)
                .ThenInclude(pl => pl.Pricings)
                .AsSplitQuery();

            var filterIndustryId = industryId ?? categoryId;
            if (filterIndustryId.HasValue)
            {
                var catName = await IndustryCatalogService.Categories(_db, user)
                    .AsNoTracking()
                    .Where(c => c.Id == filterIndustryId.Value)
                    .Select(c => c.Name)
                    .FirstOrDefaultAsync();
                if (string.IsNullOrWhiteSpace(catName))
                {
                    query = query.Where(_ => false);
                }
                else
                {
                    var normalized = catName.Trim().ToLower();
                    query = query.Where(p => p.Category != null && p.Category.Trim().ToLower() == normalized);
                }
            }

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
    /// Returns a single product by ID including ImagePath and ImageUrl.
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

    /// <summary>GET /api/products/categories - Returns dynamic product categories.</summary>
    [HttpGet("categories")]
    public async Task<IActionResult> GetCategories()
    {
        if (!HasPermission("View")) return Forbid();
        var categories = await ProductLookupHelper.GetDynamicCategoriesAsync(_db, CurrentUser());
        return Ok(new { success = true, data = categories });
    }

    /// <summary>GET /api/products/plans - Returns dynamic product plans (Basic, Standard, Premium, etc.).</summary>
    [HttpGet("plans")]
    public async Task<IActionResult> GetPlans()
    {
        if (!HasPermission("View")) return Forbid();
        var plans = await ProductLookupHelper.GetDynamicPlansAsync(_db, CurrentUser());
        return Ok(new { success = true, data = plans });
    }

    /// <summary>GET /api/products/service-types - Returns dynamic product service types (App, Web, Custom Software, etc.).</summary>
    [HttpGet("service-types")]
    public async Task<IActionResult> GetServiceTypes()
    {
        if (!HasPermission("View")) return Forbid();
        var serviceTypes = await ProductLookupHelper.GetDynamicServiceTypesAsync(_db, CurrentUser());
        return Ok(new { success = true, data = serviceTypes });
    }

    /// <summary>GET /api/products/taxes - Returns active dynamic taxes (CGST, IGST, SGST only).</summary>
    [HttpGet("taxes")]
    public async Task<IActionResult> GetTaxes()
    {
        if (!HasPermission("View")) return Forbid();
        var taxes = await ProductLookupHelper.GetDynamicProductTaxesAsync(_db, CurrentUser());
        return Ok(new { success = true, data = taxes });
    }

    /// <summary>POST /api/products (multipart/form-data with image upload)</summary>
    [HttpPost]
    [Consumes("multipart/form-data")]
    public Task<IActionResult> CreateFromForm([FromForm] ProductApiRequestModel? model) => CreateCoreAsync(model);

    /// <summary>POST /api/products (application/json)</summary>
    [HttpPost]
    [Consumes("application/json")]
    public Task<IActionResult> CreateFromJson([FromBody] ProductApiRequestModel? model) => CreateCoreAsync(model);

    /// <summary>PUT /api/products/{id} (multipart/form-data with optional image upload)</summary>
    [HttpPut("{id:int}")]
    [Consumes("multipart/form-data")]
    public Task<IActionResult> UpdateFromForm(int id, [FromForm] ProductApiRequestModel? model) => UpdateCoreAsync(id, model);

    /// <summary>PUT /api/products/{id} (application/json)</summary>
    [HttpPut("{id:int}")]
    [Consumes("application/json")]
    public Task<IActionResult> UpdateFromJson(int id, [FromBody] ProductApiRequestModel? model) => UpdateCoreAsync(id, model);

    /// <summary>DELETE /api/products/{id}</summary>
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
            var pdfPath = product.PdfPath;
            _db.Products.Remove(product);
            await _db.SaveChangesAsync();

            PortfolioImageHelper.DeleteImage(_env, imagePath);
            PortfolioImageHelper.DeleteImage(_env, pdfPath);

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

    private async Task<IActionResult> CreateCoreAsync(ProductApiRequestModel? model)
    {
        try
        {
            if (!HasPermission("Create"))
                return Forbid();

            if (model == null || string.IsNullOrWhiteSpace(model.Name))
                return BadRequest(new { success = false, message = "Product Name is required." });

            var user = CurrentUser();
            var (taxOk, taxError, resolvedTax) = await ProductLookupHelper.ResolveProductTaxAsync(
                _db, user, model.TaxId, model.TaxType, model.TaxRate);
            if (!taxOk)
                return BadRequest(new { success = false, message = taxError });

            var file = PortfolioImageHelper.PickFile(model.Image, model.File, Request);
            var imageError = PortfolioImageHelper.ValidateImage(file);
            if (imageError != null)
                return BadRequest(new { success = false, message = imageError });

            var pdfFile = PortfolioImageHelper.PickPdfFile(model.PdfFile, model.Pdf, Request);
            var pdfError = PortfolioImageHelper.ValidatePdf(pdfFile);
            if (pdfError != null)
                return BadRequest(new { success = false, message = pdfError });

            string? imagePath = file != null
                ? await PortfolioImageHelper.SaveImageAsync(_env, "products", file)
                : (string.IsNullOrWhiteSpace(model.ImagePath) ? null : model.ImagePath.Trim());
            string? pdfPath = pdfFile != null
                ? await PortfolioImageHelper.SavePdfAsync(_env, "products/pdfs", pdfFile)
                : (string.IsNullOrWhiteSpace(model.PdfPath) ? null : model.PdfPath.Trim());

            var planErrors = ProductLookupHelper.ValidatePlanItems(model.PlanItems, model.PlanDetailsJson);
            if (planErrors.Count > 0)
                return BadRequest(new { success = false, message = planErrors[0].ErrorMessage, errors = planErrors.Select(e => new { field = e.MemberName, message = e.ErrorMessage }) });

            var resolvedCategory = model.Category;
            var requestedIndustryId = model.IndustryId ?? model.IndustryCategoryId;
            if (requestedIndustryId is > 0)
            {
                var industryCat = await IndustryCatalogService.Categories(_db, user)
                    .AsNoTracking()
                    .FirstOrDefaultAsync(c => c.Id == requestedIndustryId.Value);
                if (industryCat == null)
                    return BadRequest(new { success = false, message = "Industry category not found." });
                resolvedCategory = industryCat.Name;
            }
            var categoryName = await ProductLookupHelper.EnsureCategoryAsync(_db, user, resolvedCategory);
            var serviceTypeName = await ProductLookupHelper.EnsureServiceTypeAsync(_db, user, model.ServiceType);
            var product = new Product
            {
                AdminId = PermissionChecker.IsSuperAdmin(user) ? null : user?.GetEffectiveAdminId(),
                Name = model.Name.Trim(),
                Date = ProductLookupHelper.NormalizeProductDate(model.Date),
                Category = categoryName,
                ServiceType = serviceTypeName,
                ProductCode = string.IsNullOrWhiteSpace(model.ProductCode) ? null : model.ProductCode.Trim(),
                Description = (model.Description ?? "").Trim(),
                Features = CleanFeatures(model.Features ?? ""),
                Price = model.Price ?? 0m,
                Url = NormalizeUrl(model.Url),
                ImagePath = imagePath,
                PdfPath = pdfPath,
                ShareToken = ProductLookupHelper.GenerateShareToken()
            };
            await ProductLookupHelper.SyncProductPlansAsync(_db, user, product, model.PlanItems, model.PlanDetailsJson, model.PlanType);
            ProductLookupHelper.ApplyTax(product, resolvedTax);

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

    private async Task<IActionResult> UpdateCoreAsync(int id, ProductApiRequestModel? model)
    {
        try
        {
            if (!HasPermission("Edit"))
                return Forbid();

            var product = await FindEditableProduct(id);
            if (product == null)
                return NotFound(new { success = false, message = $"Product with ID {id} not found." });

            if (model == null)
                return BadRequest(new { success = false, message = "Invalid product update payload." });

            var user = CurrentUser();
            if (model.TaxId.HasValue || !string.IsNullOrWhiteSpace(model.TaxType))
            {
                var (taxOk, taxError, resolvedTax) = await ProductLookupHelper.ResolveProductTaxAsync(
                    _db, user, model.TaxId, model.TaxType, model.TaxRate);
                if (!taxOk)
                    return BadRequest(new { success = false, message = taxError });
                ProductLookupHelper.ApplyTax(product, resolvedTax);
            }

            if (!string.IsNullOrWhiteSpace(model.Name))
                product.Name = model.Name.Trim();

            if (model.Date.HasValue)
                product.Date = ProductLookupHelper.NormalizeProductDate(model.Date);

            var requestedIndustryId = model.IndustryId ?? model.IndustryCategoryId;
            if (requestedIndustryId is > 0)
            {
                var industryCat = await IndustryCatalogService.Categories(_db, user)
                    .AsNoTracking()
                    .FirstOrDefaultAsync(c => c.Id == requestedIndustryId.Value);
                if (industryCat == null)
                    return BadRequest(new { success = false, message = "Industry category not found." });
                product.Category = await ProductLookupHelper.EnsureCategoryAsync(_db, user, industryCat.Name);
            }
            else if (model.Category != null)
                product.Category = await ProductLookupHelper.EnsureCategoryAsync(_db, user, model.Category);

            if (model.PlanItems != null || model.PlanDetailsJson != null || model.PlanType != null)
            {
                var planErrors = ProductLookupHelper.ValidatePlanItems(model.PlanItems, model.PlanDetailsJson);
                if (planErrors.Count > 0)
                    return BadRequest(new { success = false, message = planErrors[0].ErrorMessage, errors = planErrors.Select(e => new { field = e.MemberName, message = e.ErrorMessage }) });

                await ProductLookupHelper.SyncProductPlansAsync(_db, user, product, model.PlanItems, model.PlanDetailsJson, model.PlanType);
            }

            if (model.ServiceType != null)
                product.ServiceType = await ProductLookupHelper.EnsureServiceTypeAsync(_db, user, model.ServiceType);

            if (model.ProductCode != null)
                product.ProductCode = string.IsNullOrWhiteSpace(model.ProductCode) ? null : model.ProductCode.Trim();

            if (model.Description != null)
                product.Description = model.Description.Trim();

            if (model.Features != null)
                product.Features = CleanFeatures(model.Features);

            if (model.Price.HasValue && model.Price.Value >= 0)
                product.Price = model.Price.Value;

            if (model.Url != null)
                product.Url = NormalizeUrl(model.Url);

            if (string.IsNullOrWhiteSpace(product.ShareToken))
                product.ShareToken = ProductLookupHelper.GenerateShareToken();

            var file = PortfolioImageHelper.PickFile(model.Image, model.File, Request);
            if (file != null)
            {
                var imageError = PortfolioImageHelper.ValidateImage(file);
                if (imageError != null)
                    return BadRequest(new { success = false, message = imageError });

                PortfolioImageHelper.DeleteImage(_env, product.ImagePath);
                product.ImagePath = await PortfolioImageHelper.SaveImageAsync(_env, "products", file);
            }
            else if (!string.IsNullOrWhiteSpace(model.ImagePath))
            {
                product.ImagePath = model.ImagePath.Trim();
            }

            var pdfFile = PortfolioImageHelper.PickPdfFile(model.PdfFile, model.Pdf, Request);
            if (pdfFile != null)
            {
                var pdfError = PortfolioImageHelper.ValidatePdf(pdfFile);
                if (pdfError != null)
                    return BadRequest(new { success = false, message = pdfError });

                PortfolioImageHelper.DeleteImage(_env, product.PdfPath);
                product.PdfPath = await PortfolioImageHelper.SavePdfAsync(_env, "products/pdfs", pdfFile);
            }
            else if (!string.IsNullOrWhiteSpace(model.PdfPath))
            {
                product.PdfPath = model.PdfPath.Trim();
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

    private UserRoleEntry? CurrentUser() => PermissionChecker.GetCurrentUser(_db, User);

    private bool HasPermission(string action) =>
        PermissionChecker.CanPerformAction(_db, User, "Product", action);

    private async Task<Product?> FindProduct(int id) =>
        await ProductDataScope.Products(_db, CurrentUser())
            .Include(p => p.Plans)
            .ThenInclude(pl => pl.Pricings)
            .AsSplitQuery()
            .FirstOrDefaultAsync(p => p.Id == id);

    private async Task<Product?> FindEditableProduct(int id) =>
        await ProductDataScope.EditableProducts(_db, CurrentUser())
            .Include(p => p.Plans)
            .ThenInclude(pl => pl.Pricings)
            .AsSplitQuery()
            .FirstOrDefaultAsync(p => p.Id == id);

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

    private ProductResponseDto ToDto(Product p) => new()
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

public class ProductApiRequestModel
{
    public string Name { get; set; } = "";
    public DateTime? Date { get; set; }
    public string? Category { get; set; }
    public int? IndustryId { get; set; }
    public int? IndustryCategoryId { get; set; }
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

public class ProductResponseDto
{
    public int Id { get; set; }
    public int? AdminId { get; set; }
    public string Name { get; set; } = "";
    public DateTime? Date { get; set; }
    public string? Category { get; set; }
    public int? IndustryId { get; set; }
    public int? IndustryCategoryId { get; set; }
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
