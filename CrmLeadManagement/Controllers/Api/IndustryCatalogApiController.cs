<<<<<<< HEAD
using CrmLeadManagement.Models;
using CrmLeadManagement.Security;
=======
using System.Text.Json;
using CrmLeadManagement.Models;
using CrmLeadManagement.Security;
using CrmLeadManagement.Services;
>>>>>>> 915399b (update)
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
<<<<<<< HEAD
=======
using Microsoft.EntityFrameworkCore;
>>>>>>> 915399b (update)

namespace CrmLeadManagement.Controllers.Api;

/// <summary>
<<<<<<< HEAD
/// WEB API for the dynamic Industry Management page.
/// Base route: /api/industry-catalog   (JSON keys in PascalCase, like the other web APIs)
///
///   GET  meta
///   GET  categories | categories/{id}            POST/PUT (multipart or JSON)  DELETE
///   GET  items?categoryId=&amp;kind=&amp;search=&amp;type=&amp;status=   GET items/{id}
///   GET  products | products/{id}                POST/PUT (multipart or JSON)  DELETE
///   GET  services | services/{id}                POST/PUT (multipart or JSON)  DELETE
///   GET  custom-software | custom-software/{id}  POST/PUT (multipart or JSON)  DELETE
///
/// All logic lives in <see cref="IndustryCatalogControllerBase"/>; the App API uses the same code.
=======
/// REST API for the dynamic Industry Management page.
/// Base route: /api/industry-catalog
///
///   GET    /meta                         product types, pricing types, icons, permissions
///   GET    /categories                   all categories with product counts
///   GET    /categories/{id}
///   POST   /categories                   multipart/form-data
///   PUT    /categories/{id}              multipart/form-data
///   DELETE /categories/{id}              deletes the category and its products
///   GET    /products?categoryId=&amp;search=&amp;type=&amp;status=
///   GET    /products/{id}
///   POST   /products                     multipart/form-data
///   PUT    /products/{id}                multipart/form-data
///   DELETE /products/{id}
///
>>>>>>> 915399b (update)
/// The older /api/industry (demo links) API is unchanged.
/// </summary>
[ApiController]
[Route("api/industry-catalog")]
[Produces("application/json")]
[Authorize(AuthenticationSchemes = CookieAuthenticationDefaults.AuthenticationScheme + "," + BearerTokenAuthenticationHandler.SchemeName)]
<<<<<<< HEAD
public class IndustryCatalogApiController : IndustryCatalogControllerBase
{
    public IndustryCatalogApiController(AppDbContext db, ILogger<IndustryCatalogApiController> logger,
        IWebHostEnvironment env, IAntiforgery antiforgery)
        : base(db, logger, env, antiforgery)
    {
    }
=======
public class IndustryCatalogApiController : ControllerBase
{
    private const string ImageFolder = "industry-catalog";
    private const int MaxCustomFields = 30;

    private readonly AppDbContext _db;
    private readonly ILogger<IndustryCatalogApiController> _logger;
    private readonly IWebHostEnvironment _env;
    private readonly IAntiforgery _antiforgery;

    public IndustryCatalogApiController(AppDbContext db, ILogger<IndustryCatalogApiController> logger,
        IWebHostEnvironment env, IAntiforgery antiforgery)
    {
        _db = db;
        _logger = logger;
        _env = env;
        _antiforgery = antiforgery;
    }

    // ───────────────────────────── Meta ─────────────────────────────

    [HttpGet("meta")]
    public async Task<IActionResult> Meta()
    {
        if (!HasPermission("View")) return Forbidden();
        var user = CurrentUser();
        await IndustryCatalogService.EnsureSeededAsync(_db, user, _logger);

        var usedTypes = await IndustryCatalogService.Products(_db, user)
            .Select(p => p.ProductType).Distinct().ToListAsync();
        var usedPricing = await IndustryCatalogService.Products(_db, user)
            .Where(p => p.PricingType != null).Select(p => p.PricingType!).Distinct().ToListAsync();

        return Ok(new
        {
            Success = true,
            Data = new
            {
                ProductTypes = Merge(IndustryCatalogDefaults.ProductTypes, usedTypes),
                PricingTypes = Merge(IndustryCatalogDefaults.PricingTypes, usedPricing),
                Statuses = IndustryCatalogDefaults.Statuses,
                Icons = IndustryCatalogDefaults.Icons,
                Permissions = new
                {
                    CanCreate = HasPermission("Create"),
                    CanEdit = HasPermission("Edit"),
                    CanDelete = HasPermission("Delete")
                }
            }
        });
    }

    // ─────────────────────────── Categories ───────────────────────────

    [HttpGet("categories")]
    public async Task<IActionResult> GetCategories([FromQuery] bool includeInactive = true)
    {
        if (!HasPermission("View")) return Forbidden();
        var user = CurrentUser();
        await IndustryCatalogService.EnsureSeededAsync(_db, user, _logger);

        var query = IndustryCatalogService.Categories(_db, user).AsNoTracking();
        if (!includeInactive) query = query.Where(c => c.IsActive);

        var categories = await query
            .OrderBy(c => c.SortOrder).ThenBy(c => c.Name)
            .Select(c => new { Category = c, ProductCount = c.Products.Count })
            .ToListAsync();

        return Ok(new
        {
            Success = true,
            Data = categories.Select(x => ToCategoryDto(x.Category, x.ProductCount)).ToList()
        });
    }

    [HttpGet("categories/{id:int}")]
    public async Task<IActionResult> GetCategory(int id)
    {
        if (!HasPermission("View")) return Forbidden();
        var row = await IndustryCatalogService.Categories(_db, CurrentUser()).AsNoTracking()
            .Where(c => c.Id == id)
            .Select(c => new { Category = c, ProductCount = c.Products.Count })
            .FirstOrDefaultAsync();
        if (row == null) return NotFoundError("Category not found.");

        return Ok(new { Success = true, Data = ToCategoryDto(row.Category, row.ProductCount) });
    }

    [HttpPost("categories")]
    [Consumes("multipart/form-data", "application/x-www-form-urlencoded")]
    public async Task<IActionResult> CreateCategory([FromForm] IndustryCategoryInput input)
    {
        if (!HasPermission("Create")) return Forbidden();
        if (await CsrfFailedAsync()) return CsrfError();

        var user = CurrentUser();
        if (!IndustryCatalogService.TryGetOwner(user, out var adminId)) return Forbidden();

        var errors = await ValidateCategoryAsync(input, null, user);
        if (errors.Count > 0) return ValidationError(errors);

        var now = DateTime.UtcNow;
        var nextOrder = (await IndustryCatalogService.Categories(_db, user).MaxAsync(c => (int?)c.SortOrder) ?? 0) + 1;
        var category = new IndustryCategory
        {
            AdminId = adminId,
            Name = input.Name!.Trim(),
            Icon = CleanIcon(input.Icon),
            ShortDescription = Clean(input.ShortDescription),
            FullDescription = Clean(input.FullDescription),
            IsActive = input.IsActive ?? true,
            SortOrder = input.SortOrder ?? nextOrder,
            CreatedAt = now,
            UpdatedAt = now
        };

        string? savedImage = null;
        if (input.Image is { Length: > 0 })
        {
            savedImage = await PortfolioImageHelper.SaveImageAsync(_env, ImageFolder, input.Image);
            category.ImagePath = savedImage;
        }

        _db.IndustryCategories.Add(category);
        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
        {
            PortfolioImageHelper.DeleteImage(_env, savedImage);
            _logger.LogError(ex, "Failed to create industry category {Name}", category.Name);
            return ServerError("Category could not be saved. Please try again.");
        }

        return StatusCode(StatusCodes.Status201Created, new
        {
            Success = true,
            Message = $"Category '{category.Name}' created.",
            Data = ToCategoryDto(category, 0)
        });
    }

    [HttpPut("categories/{id:int}")]
    [Consumes("multipart/form-data", "application/x-www-form-urlencoded")]
    public async Task<IActionResult> UpdateCategory(int id, [FromForm] IndustryCategoryInput input)
    {
        if (!HasPermission("Edit")) return Forbidden();
        if (await CsrfFailedAsync()) return CsrfError();

        var user = CurrentUser();
        var category = await IndustryCatalogService.Categories(_db, user).FirstOrDefaultAsync(c => c.Id == id);
        if (category == null) return NotFoundError("Category not found.");

        var errors = await ValidateCategoryAsync(input, id, user);
        if (errors.Count > 0) return ValidationError(errors);

        category.Name = input.Name!.Trim();
        category.Icon = CleanIcon(input.Icon);
        category.ShortDescription = Clean(input.ShortDescription);
        category.FullDescription = Clean(input.FullDescription);
        if (input.IsActive.HasValue) category.IsActive = input.IsActive.Value;
        if (input.SortOrder.HasValue) category.SortOrder = input.SortOrder.Value;
        category.UpdatedAt = DateTime.UtcNow;

        var oldImage = category.ImagePath;
        string? newImage = null;
        if (input.Image is { Length: > 0 })
        {
            newImage = await PortfolioImageHelper.SaveImageAsync(_env, ImageFolder, input.Image);
            category.ImagePath = newImage;
        }
        else if (input.RemoveImage)
        {
            category.ImagePath = null;
        }

        try
        {
            await _db.SaveChangesAsync();
            if (category.ImagePath != oldImage) PortfolioImageHelper.DeleteImage(_env, oldImage);
        }
        catch (DbUpdateException ex)
        {
            PortfolioImageHelper.DeleteImage(_env, newImage);
            _logger.LogError(ex, "Failed to update industry category {Id}", id);
            return ServerError("Category could not be updated. Please try again.");
        }

        var count = await _db.IndustryProducts.CountAsync(p => p.IndustryCategoryId == id);
        return Ok(new { Success = true, Message = "Category updated.", Data = ToCategoryDto(category, count) });
    }

    [HttpDelete("categories/{id:int}")]
    public async Task<IActionResult> DeleteCategory(int id)
    {
        if (!HasPermission("Delete")) return Forbidden();
        if (await CsrfFailedAsync()) return CsrfError();

        var category = await IndustryCatalogService.Categories(_db, CurrentUser())
            .Include(c => c.Products)
            .FirstOrDefaultAsync(c => c.Id == id);
        if (category == null) return NotFoundError("Category not found.");

        var images = category.Products.Select(p => p.ImagePath).Append(category.ImagePath).ToList();
        var productCount = category.Products.Count;
        _db.IndustryCategories.Remove(category);   // products are removed with it (cascade)

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
        {
            _logger.LogError(ex, "Failed to delete industry category {Id}", id);
            return ServerError("Category could not be deleted. Please try again.");
        }

        foreach (var image in images) PortfolioImageHelper.DeleteImage(_env, image);
        return Ok(new
        {
            Success = true,
            Message = productCount > 0
                ? $"Category '{category.Name}' and its {productCount} product(s) deleted."
                : $"Category '{category.Name}' deleted."
        });
    }

    // ──────────────────────────── Products ────────────────────────────

    [HttpGet("products")]
    public async Task<IActionResult> GetProducts([FromQuery] int? categoryId, [FromQuery] string? search,
        [FromQuery] string? type, [FromQuery] string? status)
    {
        if (!HasPermission("View")) return Forbidden();

        var query = IndustryCatalogService.Products(_db, CurrentUser())
            .AsNoTracking()
            .Include(p => p.IndustryCategory)
            .AsQueryable();

        if (categoryId.HasValue) query = query.Where(p => p.IndustryCategoryId == categoryId.Value);
        if (!string.IsNullOrWhiteSpace(type))
        {
            var t = type.Trim().ToLower();
            query = query.Where(p => p.ProductType.ToLower() == t);
        }
        if (!string.IsNullOrWhiteSpace(status))
        {
            var s = status.Trim().ToLower();
            query = query.Where(p => p.Status.ToLower() == s);
        }
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(p =>
                p.Name.ToLower().Contains(term) ||
                p.ProductType.ToLower().Contains(term) ||
                (p.ShortDescription != null && p.ShortDescription.ToLower().Contains(term)) ||
                (p.Technologies != null && p.Technologies.ToLower().Contains(term)) ||
                (p.Features != null && p.Features.ToLower().Contains(term)));
        }

        var products = await query.OrderBy(p => p.SortOrder).ThenBy(p => p.Name).ToListAsync();
        return Ok(new { Success = true, Data = products.Select(ToProductDto).ToList() });
    }

    [HttpGet("products/{id:int}")]
    public async Task<IActionResult> GetProduct(int id)
    {
        if (!HasPermission("View")) return Forbidden();
        var product = await IndustryCatalogService.Products(_db, CurrentUser())
            .AsNoTracking()
            .Include(p => p.IndustryCategory)
            .FirstOrDefaultAsync(p => p.Id == id);
        if (product == null) return NotFoundError("Product not found.");

        return Ok(new { Success = true, Data = ToProductDto(product) });
    }

    [HttpPost("products")]
    [Consumes("multipart/form-data", "application/x-www-form-urlencoded")]
    public async Task<IActionResult> CreateProduct([FromForm] IndustryProductInput input)
    {
        if (!HasPermission("Create")) return Forbidden();
        if (await CsrfFailedAsync()) return CsrfError();

        var user = CurrentUser();
        if (!IndustryCatalogService.TryGetOwner(user, out var adminId)) return Forbidden();

        var (errors, category, customJson) = await ValidateProductAsync(input, user);
        if (errors.Count > 0) return ValidationError(errors);

        var now = DateTime.UtcNow;
        var nextOrder = (await _db.IndustryProducts.Where(p => p.IndustryCategoryId == category!.Id)
            .MaxAsync(p => (int?)p.SortOrder) ?? 0) + 1;

        var product = new IndustryProduct
        {
            AdminId = adminId,
            IndustryCategoryId = category!.Id,
            SortOrder = nextOrder,
            CreatedAt = now
        };
        ApplyProduct(product, input, customJson);

        string? savedImage = null;
        if (input.Image is { Length: > 0 })
        {
            savedImage = await PortfolioImageHelper.SaveImageAsync(_env, ImageFolder, input.Image);
            product.ImagePath = savedImage;
        }

        _db.IndustryProducts.Add(product);
        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
        {
            PortfolioImageHelper.DeleteImage(_env, savedImage);
            _logger.LogError(ex, "Failed to create industry product {Name}", product.Name);
            return ServerError("Product could not be saved. Please try again.");
        }

        product.IndustryCategory = category;
        return StatusCode(StatusCodes.Status201Created, new
        {
            Success = true,
            Message = $"Product '{product.Name}' added to {category.Name}.",
            Data = ToProductDto(product)
        });
    }

    [HttpPut("products/{id:int}")]
    [Consumes("multipart/form-data", "application/x-www-form-urlencoded")]
    public async Task<IActionResult> UpdateProduct(int id, [FromForm] IndustryProductInput input)
    {
        if (!HasPermission("Edit")) return Forbidden();
        if (await CsrfFailedAsync()) return CsrfError();

        var user = CurrentUser();
        var product = await IndustryCatalogService.Products(_db, user).FirstOrDefaultAsync(p => p.Id == id);
        if (product == null) return NotFoundError("Product not found.");

        var (errors, category, customJson) = await ValidateProductAsync(input, user);
        if (errors.Count > 0) return ValidationError(errors);

        product.IndustryCategoryId = category!.Id;
        ApplyProduct(product, input, customJson);

        var oldImage = product.ImagePath;
        string? newImage = null;
        if (input.Image is { Length: > 0 })
        {
            newImage = await PortfolioImageHelper.SaveImageAsync(_env, ImageFolder, input.Image);
            product.ImagePath = newImage;
        }
        else if (input.RemoveImage)
        {
            product.ImagePath = null;
        }

        try
        {
            await _db.SaveChangesAsync();
            if (product.ImagePath != oldImage) PortfolioImageHelper.DeleteImage(_env, oldImage);
        }
        catch (DbUpdateException ex)
        {
            PortfolioImageHelper.DeleteImage(_env, newImage);
            _logger.LogError(ex, "Failed to update industry product {Id}", id);
            return ServerError("Product could not be updated. Please try again.");
        }

        product.IndustryCategory = category;
        return Ok(new { Success = true, Message = "Product updated.", Data = ToProductDto(product) });
    }

    [HttpDelete("products/{id:int}")]
    public async Task<IActionResult> DeleteProduct(int id)
    {
        if (!HasPermission("Delete")) return Forbidden();
        if (await CsrfFailedAsync()) return CsrfError();

        var product = await IndustryCatalogService.Products(_db, CurrentUser()).FirstOrDefaultAsync(p => p.Id == id);
        if (product == null) return NotFoundError("Product not found.");

        var image = product.ImagePath;
        _db.IndustryProducts.Remove(product);
        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
        {
            _logger.LogError(ex, "Failed to delete industry product {Id}", id);
            return ServerError("Product could not be deleted. Please try again.");
        }

        PortfolioImageHelper.DeleteImage(_env, image);
        return Ok(new { Success = true, Message = $"Product '{product.Name}' deleted." });
    }

    // ───────────────────────────── Helpers ─────────────────────────────

    private async Task<Dictionary<string, string>> ValidateCategoryAsync(IndustryCategoryInput input, int? id, UserRoleEntry? user)
    {
        var errors = new Dictionary<string, string>();
        var name = input.Name?.Trim() ?? "";

        if (name.Length == 0) errors["Name"] = "Category name is required.";
        else if (name.Length > 100) errors["Name"] = "Category name can be at most 100 characters.";
        else
        {
            var lower = name.ToLower();
            var duplicate = await IndustryCatalogService.Categories(_db, user)
                .AnyAsync(c => c.Name.ToLower() == lower && (!id.HasValue || c.Id != id.Value));
            if (duplicate) errors["Name"] = $"A category named '{name}' already exists.";
        }

        if ((input.ShortDescription?.Length ?? 0) > 500) errors["ShortDescription"] = "Short description can be at most 500 characters.";
        if ((input.FullDescription?.Length ?? 0) > 4000) errors["FullDescription"] = "Full description can be at most 4000 characters.";

        var imageError = PortfolioImageHelper.ValidateImage(input.Image);
        if (imageError != null) errors["Image"] = imageError;

        return errors;
    }

    private async Task<(Dictionary<string, string> Errors, IndustryCategory? Category, string? CustomJson)> ValidateProductAsync(
        IndustryProductInput input, UserRoleEntry? user)
    {
        var errors = new Dictionary<string, string>();

        IndustryCategory? category = null;
        if (input.IndustryCategoryId is not > 0) errors["IndustryCategoryId"] = "Select a category.";
        else
        {
            category = await IndustryCatalogService.Categories(_db, user)
                .FirstOrDefaultAsync(c => c.Id == input.IndustryCategoryId.Value);
            if (category == null) errors["IndustryCategoryId"] = "Category not found.";
        }

        var name = input.Name?.Trim() ?? "";
        if (name.Length == 0) errors["Name"] = "Product name is required.";
        else if (name.Length > 200) errors["Name"] = "Product name can be at most 200 characters.";

        var type = input.ProductType?.Trim() ?? "";
        if (type.Length == 0) errors["ProductType"] = "Product type is required.";
        else if (type.Length > 50) errors["ProductType"] = "Product type can be at most 50 characters.";

        CheckLength(errors, "ShortDescription", input.ShortDescription, 500);
        CheckLength(errors, "FullDescription", input.FullDescription, 8000);
        CheckLength(errors, "Features", input.Features, 4000);
        CheckLength(errors, "Modules", input.Modules, 4000);
        CheckLength(errors, "Technologies", input.Technologies, 1000);
        CheckLength(errors, "Platforms", input.Platforms, 500);
        CheckLength(errors, "PricingType", input.PricingType, 50);
        CheckLength(errors, "PricingDetails", input.PricingDetails, 2000);

        if (!IsValidUrl(input.DemoUrl)) errors["DemoUrl"] = "Enter a valid URL, e.g. www.example.com/demo";
        if (!IsValidUrl(input.LiveUrl)) errors["LiveUrl"] = "Enter a valid URL, e.g. www.example.com";

        CheckPrice(errors, "DevelopmentPrice", input.DevelopmentPrice);
        CheckPrice(errors, "MonthlyMaintenancePrice", input.MonthlyMaintenancePrice);
        CheckPrice(errors, "YearlyMaintenancePrice", input.YearlyMaintenancePrice);

        var status = input.Status?.Trim();
        if (!string.IsNullOrEmpty(status) &&
            !IndustryCatalogDefaults.Statuses.Contains(status, StringComparer.OrdinalIgnoreCase))
        {
            errors["Status"] = "Status must be Active, Inactive or Draft.";
        }

        string? customJson = null;
        if (!string.IsNullOrWhiteSpace(input.CustomFieldsJson))
        {
            try
            {
                var fields = JsonSerializer.Deserialize<List<IndustryCustomField>>(input.CustomFieldsJson,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new();
                var cleaned = fields
                    .Select(f => new IndustryCustomField { Label = (f.Label ?? "").Trim(), Value = (f.Value ?? "").Trim() })
                    .Where(f => f.Label.Length > 0)
                    .ToList();
                if (cleaned.Count > MaxCustomFields) errors["CustomFields"] = $"At most {MaxCustomFields} extra fields are allowed.";
                else if (cleaned.Any(f => f.Label.Length > 100 || f.Value.Length > 1000))
                    errors["CustomFields"] = "Extra field labels can be 100 and values 1000 characters at most.";
                else customJson = cleaned.Count == 0 ? null : JsonSerializer.Serialize(cleaned);
            }
            catch (JsonException)
            {
                errors["CustomFields"] = "Extra fields could not be read.";
            }
        }

        var imageError = PortfolioImageHelper.ValidateImage(input.Image);
        if (imageError != null) errors["Image"] = imageError;

        return (errors, category, customJson);
    }

    private static void ApplyProduct(IndustryProduct product, IndustryProductInput input, string? customJson)
    {
        product.Name = input.Name!.Trim();
        product.ProductType = input.ProductType!.Trim();
        product.ShortDescription = Clean(input.ShortDescription);
        product.FullDescription = Clean(input.FullDescription);
        product.Features = Clean(input.Features);
        product.Modules = Clean(input.Modules);
        product.Technologies = JoinComma(input.Technologies);
        product.Platforms = JoinComma(input.Platforms);
        product.DemoUrl = NormalizeUrl(input.DemoUrl);
        product.LiveUrl = NormalizeUrl(input.LiveUrl);
        product.DevelopmentPrice = input.DevelopmentPrice;
        product.MonthlyMaintenancePrice = input.MonthlyMaintenancePrice;
        product.YearlyMaintenancePrice = input.YearlyMaintenancePrice;
        product.PricingType = Clean(input.PricingType);
        product.PricingDetails = Clean(input.PricingDetails);
        product.Status = string.IsNullOrWhiteSpace(input.Status)
            ? "Active"
            : IndustryCatalogDefaults.Statuses.First(s => string.Equals(s, input.Status.Trim(), StringComparison.OrdinalIgnoreCase));
        product.CustomFieldsJson = customJson;
        product.UpdatedAt = DateTime.UtcNow;
    }

    private object ToCategoryDto(IndustryCategory c, int productCount) => new
    {
        c.Id,
        c.Name,
        c.Icon,
        ImageUrl = PortfolioImageHelper.ToImageUrl(Request, c.ImagePath),
        c.ShortDescription,
        c.FullDescription,
        c.IsActive,
        c.SortOrder,
        ProductCount = productCount,
        c.CreatedAt,
        c.UpdatedAt
    };

    private object ToProductDto(IndustryProduct p) => new
    {
        p.Id,
        p.IndustryCategoryId,
        CategoryName = p.IndustryCategory?.Name,
        p.Name,
        p.ProductType,
        p.ShortDescription,
        p.FullDescription,
        p.Features,
        FeatureList = IndustryCatalogService.SplitLines(p.Features),
        p.Modules,
        ModuleList = IndustryCatalogService.SplitLines(p.Modules),
        p.Technologies,
        TechnologyList = IndustryCatalogService.SplitComma(p.Technologies),
        p.Platforms,
        PlatformList = IndustryCatalogService.SplitComma(p.Platforms),
        p.DemoUrl,
        p.LiveUrl,
        ImageUrl = PortfolioImageHelper.ToImageUrl(Request, p.ImagePath),
        p.DevelopmentPrice,
        p.MonthlyMaintenancePrice,
        p.YearlyMaintenancePrice,
        p.PricingType,
        p.PricingDetails,
        p.Status,
        CustomFields = ReadCustomFields(p.CustomFieldsJson),
        p.SortOrder,
        p.CreatedAt,
        p.UpdatedAt
    };

    private static List<IndustryCustomField> ReadCustomFields(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new();
        try { return JsonSerializer.Deserialize<List<IndustryCustomField>>(json) ?? new(); }
        catch (JsonException) { return new(); }
    }

    private async Task<bool> CsrfFailedAsync()
    {
        // Mobile/API clients use a Bearer token and are not exposed to CSRF.
        var auth = Request.Headers.Authorization.ToString();
        if (auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return false;

        try
        {
            await _antiforgery.ValidateRequestAsync(HttpContext);
            return false;
        }
        catch (AntiforgeryValidationException)
        {
            return true;
        }
    }

    private static List<string> Merge(IEnumerable<string> defaults, IEnumerable<string> used) =>
        defaults.Concat(used.Where(u => !string.IsNullOrWhiteSpace(u)).Select(u => u.Trim()))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static void CheckLength(Dictionary<string, string> errors, string field, string? value, int max)
    {
        if ((value?.Length ?? 0) > max) errors[field] = $"Can be at most {max} characters.";
    }

    private static void CheckPrice(Dictionary<string, string> errors, string field, decimal? value)
    {
        if (value is < 0 or > 9_999_999_999_999m) errors[field] = "Enter an amount of 0 or more.";
    }

    private static bool IsValidUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return true;
        var normalized = NormalizeUrl(url)!;
        return normalized.Length <= 2048 &&
               Uri.TryCreate(normalized, UriKind.Absolute, out var uri) &&
               (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) &&
               uri.Host.Contains('.');
    }

    private static string? NormalizeUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        var trimmed = url.Trim();
        return trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
               trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            ? trimmed
            : "https://" + trimmed;
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? JoinComma(string? value)
    {
        var parts = IndustryCatalogService.SplitComma(value);
        return parts.Count == 0 ? null : string.Join(", ", parts);
    }

    private static string? CleanIcon(string? icon)
    {
        if (string.IsNullOrWhiteSpace(icon)) return null;
        var value = icon.Trim().Replace("bi-", "", StringComparison.OrdinalIgnoreCase);
        return value.Length <= 50 && value.All(ch => char.IsLetterOrDigit(ch) || ch == '-') ? value : null;
    }

    private UserRoleEntry? CurrentUser() => PermissionChecker.GetCurrentUser(_db, User);

    private bool HasPermission(string action) =>
        PermissionChecker.CanPerformAction(_db, User, "Product", action);

    private ObjectResult Forbidden() =>
        StatusCode(StatusCodes.Status403Forbidden, new { Success = false, Message = "You do not have permission for this action." });

    private NotFoundObjectResult NotFoundError(string message) => NotFound(new { Success = false, Message = message });

    private BadRequestObjectResult ValidationError(Dictionary<string, string> errors) =>
        BadRequest(new { Success = false, Message = errors.Values.First(), Errors = errors });

    private BadRequestObjectResult CsrfError() =>
        BadRequest(new { Success = false, Message = "Your session expired. Please refresh the page and try again." });

    private ObjectResult ServerError(string message) =>
        StatusCode(StatusCodes.Status500InternalServerError, new { Success = false, Message = message });
}

public class IndustryCategoryInput
{
    public string? Name { get; set; }
    public string? Icon { get; set; }
    public string? ShortDescription { get; set; }
    public string? FullDescription { get; set; }
    public bool? IsActive { get; set; }
    public int? SortOrder { get; set; }
    public IFormFile? Image { get; set; }
    public bool RemoveImage { get; set; }
}

public class IndustryProductInput
{
    public int? IndustryCategoryId { get; set; }
    public string? Name { get; set; }
    public string? ProductType { get; set; }
    public string? ShortDescription { get; set; }
    public string? FullDescription { get; set; }
    public string? Features { get; set; }
    public string? Modules { get; set; }
    public string? Technologies { get; set; }
    public string? Platforms { get; set; }
    public string? DemoUrl { get; set; }
    public string? LiveUrl { get; set; }
    public decimal? DevelopmentPrice { get; set; }
    public decimal? MonthlyMaintenancePrice { get; set; }
    public decimal? YearlyMaintenancePrice { get; set; }
    public string? PricingType { get; set; }
    public string? PricingDetails { get; set; }
    public string? Status { get; set; }
    public string? CustomFieldsJson { get; set; }
    public IFormFile? Image { get; set; }
    public bool RemoveImage { get; set; }
>>>>>>> 915399b (update)
}
