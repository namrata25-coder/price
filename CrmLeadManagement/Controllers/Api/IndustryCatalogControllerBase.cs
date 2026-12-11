using System.Text.Json;
using CrmLeadManagement.Models;
using CrmLeadManagement.Security;
using CrmLeadManagement.Services;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CrmLeadManagement.Controllers.Api;

/// <summary>
/// Shared logic for the Industry catalog APIs. Two controllers expose it:
///   Web: /api/industry-catalog          (IndustryCatalogApiController, PascalCase JSON)
///   App: /api/v1/app/industry-catalog   (AppIndustryCatalogController, camelCase JSON)
///
/// Endpoints (relative to the base route):
///   GET    meta
///   GET    categories | categories/{id}      POST categories      PUT categories/{id}      DELETE categories/{id}
///   GET    items?categoryId=&amp;kind=&amp;search=&amp;type=&amp;status=   (products + services + custom software together)
///   GET    items/{id}
///   GET    products | products/{id}          POST products        PUT products/{id}        DELETE products/{id}
///   GET    services | services/{id}          POST services        PUT services/{id}        DELETE services/{id}
///   GET    custom-software | custom-software/{id}   POST custom-software   PUT custom-software/{id}   DELETE custom-software/{id}
///
/// Every POST and PUT accepts multipart/form-data (image file in "Image") and application/json
/// (image as base64 in "ImageBase64" + "ImageFileName").
/// </summary>
public abstract class IndustryCatalogControllerBase : ControllerBase
{
    private const string ImageFolder = "industry-catalog";
    private const int MaxCustomFields = 30;
    private const string FormTypes = "multipart/form-data";
    private const string UrlEncoded = "application/x-www-form-urlencoded";
    private const string Json = "application/json";

    protected readonly AppDbContext Db;
    protected readonly ILogger Logger;
    private readonly IWebHostEnvironment _env;
    private readonly IAntiforgery _antiforgery;

    protected IndustryCatalogControllerBase(AppDbContext db, ILogger logger, IWebHostEnvironment env, IAntiforgery antiforgery)
    {
        Db = db;
        Logger = logger;
        _env = env;
        _antiforgery = antiforgery;
    }

    /// <summary>Writes a response body. The App API overrides this to use camelCase.</summary>
    protected virtual IActionResult Send(int statusCode, object body) => StatusCode(statusCode, body);

    // ═══════════════════════════════ Meta ═══════════════════════════════

    [HttpGet("meta")]
    public async Task<IActionResult> Meta()
    {
        if (!HasPermission("View")) return Forbidden();
        var user = CurrentUser();
        await IndustryCatalogService.EnsureSeededAsync(Db, user, Logger);

        var used = await IndustryCatalogService.Products(Db, user)
            .Select(p => new UsedValues
            {
                Kind = p.Kind,
                ProductType = p.ProductType,
                PricingType = p.PricingType,
                DeploymentType = p.DeploymentType,
                LicenseType = p.LicenseType
            })
            .Distinct()
            .ToListAsync();

        List<string> UsedOf(string kind, Func<UsedValues, string?> pick) =>
            used.Where(u => u.Kind == kind).Select(pick).Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v!).ToList();

        return Send(200, new
        {
            Success = true,
            Data = new
            {
                Kinds = IndustryItemKinds.All.Select(k => new { Value = k, Label = IndustryItemKinds.Label(k) }),
                ProductTypes = Merge(IndustryCatalogDefaults.ProductTypes, UsedOf(IndustryItemKinds.Product, u => u.ProductType)),
                ServiceTypes = Merge(IndustryCatalogDefaults.ServiceTypes, UsedOf(IndustryItemKinds.Service, u => u.ProductType)),
                SoftwareCategories = Merge(IndustryCatalogDefaults.SoftwareCategories, UsedOf(IndustryItemKinds.CustomSoftware, u => u.ProductType)),
                PricingTypes = Merge(IndustryCatalogDefaults.PricingTypes, UsedOf(IndustryItemKinds.Product, u => u.PricingType)),
                ServicePricingTypes = Merge(IndustryCatalogDefaults.ServicePricingTypes, UsedOf(IndustryItemKinds.Service, u => u.PricingType)),
                SoftwarePricingTypes = Merge(IndustryCatalogDefaults.PricingTypes, UsedOf(IndustryItemKinds.CustomSoftware, u => u.PricingType)),
                DeploymentTypes = Merge(IndustryCatalogDefaults.DeploymentTypes, UsedOf(IndustryItemKinds.CustomSoftware, u => u.DeploymentType)),
                LicenseTypes = Merge(IndustryCatalogDefaults.LicenseTypes, UsedOf(IndustryItemKinds.CustomSoftware, u => u.LicenseType)),
                Taxes = (await ProductLookupHelper.GetDynamicProductTaxesAsync(Db, user))
                    .Select(tax => new { tax.Id, tax.TaxName, tax.TaxType, tax.TaxRate }),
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

    private sealed class UsedValues
    {
        public string Kind { get; set; } = "";
        public string ProductType { get; set; } = "";
        public string? PricingType { get; set; }
        public string? DeploymentType { get; set; }
        public string? LicenseType { get; set; }
    }

    // ═════════════════════════════ Categories ═════════════════════════════

    [HttpGet("categories")]
    public async Task<IActionResult> GetCategories([FromQuery] bool includeInactive = true)
    {
        if (!HasPermission("View")) return Forbidden();
        var user = CurrentUser();
        await IndustryCatalogService.EnsureSeededAsync(Db, user, Logger);

        var query = IndustryCatalogService.Categories(Db, user).AsNoTracking();
        if (!includeInactive) query = query.Where(c => c.IsActive);

        var rows = await CategoryRows(query).ToListAsync();
        var portfolio = await PortfolioCountsAsync();
        return Send(200, new { Success = true, Data = rows.Select(r => ToCategoryDto(r, portfolio)).ToList() });
    }

    [HttpGet("categories/{id:int}")]
    public async Task<IActionResult> GetCategory(int id)
    {
        if (!HasPermission("View")) return Forbidden();
        var row = await CategoryRows(IndustryCatalogService.Categories(Db, CurrentUser()).AsNoTracking().Where(c => c.Id == id))
            .FirstOrDefaultAsync();
        return row == null
            ? NotFoundError("Category not found.")
            : Send(200, new { Success = true, Data = ToCategoryDto(row, await PortfolioCountsAsync()) });
    }

    [HttpPost("categories")]
    [Consumes(FormTypes, UrlEncoded)]
    public Task<IActionResult> CreateCategoryForm([FromForm] IndustryCategoryInput input) => SaveCategoryAsync(null, input);

    [HttpPost("categories")]
    [Consumes(Json)]
    public Task<IActionResult> CreateCategoryJson([FromBody] IndustryCategoryInput input) => SaveCategoryAsync(null, input);

    [HttpPut("categories/{id:int}")]
    [Consumes(FormTypes, UrlEncoded)]
    public Task<IActionResult> UpdateCategoryForm(int id, [FromForm] IndustryCategoryInput input) => SaveCategoryAsync(id, input);

    [HttpPut("categories/{id:int}")]
    [Consumes(Json)]
    public Task<IActionResult> UpdateCategoryJson(int id, [FromBody] IndustryCategoryInput input) => SaveCategoryAsync(id, input);

    [HttpDelete("categories/{id:int}")]
    public async Task<IActionResult> DeleteCategory(int id)
    {
        if (!HasPermission("Delete")) return Forbidden();
        if (await CsrfFailedAsync()) return CsrfError();

        var category = await IndustryCatalogService.Categories(Db, CurrentUser())
            .Include(c => c.Products)
            .FirstOrDefaultAsync(c => c.Id == id);
        if (category == null) return NotFoundError("Category not found.");

        var images = category.Products.Select(p => p.ImagePath).Append(category.ImagePath).ToList();
        var itemCount = category.Products.Count;
        Db.IndustryCategories.Remove(category);   // items are removed with it (cascade)

        try
        {
            await Db.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
        {
            Logger.LogError(ex, "Failed to delete industry category {Id}", id);
            return ServerError("Category could not be deleted. Please try again.");
        }

        foreach (var image in images) PortfolioImageHelper.DeleteImage(_env, image);
        return Send(200, new
        {
            Success = true,
            Message = itemCount > 0
                ? $"Category '{category.Name}' and its {itemCount} item(s) deleted."
                : $"Category '{category.Name}' deleted."
        });
    }

    private async Task<IActionResult> SaveCategoryAsync(int? id, IndustryCategoryInput? input)
    {
        if (!HasPermission(id.HasValue ? "Edit" : "Create")) return Forbidden();
        if (await CsrfFailedAsync()) return CsrfError();
        if (input == null) return ValidationError(new() { ["_form"] = "Request body is required." });

        var user = CurrentUser();
        if (!IndustryCatalogService.TryGetOwner(user, out var adminId)) return Forbidden();

        IndustryCategory? category = null;
        if (id.HasValue)
        {
            category = await IndustryCatalogService.Categories(Db, user).FirstOrDefaultAsync(c => c.Id == id.Value);
            if (category == null) return NotFoundError("Category not found.");
        }

        var errors = new Dictionary<string, string>();
        var name = input.Name?.Trim() ?? "";
        if (name.Length == 0) errors["Name"] = "Category name is required.";
        else if (name.Length > 100) errors["Name"] = "Category name can be at most 100 characters.";
        else
        {
            var lower = name.ToLower();
            var duplicate = await IndustryCatalogService.Categories(Db, user)
                .AnyAsync(c => c.Name.ToLower() == lower && (!id.HasValue || c.Id != id.Value));
            if (duplicate) errors["Name"] = $"A category named '{name}' already exists.";
        }
        CheckLength(errors, "ShortDescription", input.ShortDescription, 500);
        CheckLength(errors, "FullDescription", input.FullDescription, 4000);

        var (image, imageError) = ResolveImage(input.Image, input.ImageBase64, input.ImageFileName);
        if (imageError != null) errors["Image"] = imageError;
        if (errors.Count > 0) return ValidationError(errors);

        var now = DateTime.UtcNow;
        if (category == null)
        {
            var nextOrder = (await IndustryCatalogService.Categories(Db, user).MaxAsync(c => (int?)c.SortOrder) ?? 0) + 1;
            category = new IndustryCategory { AdminId = adminId, CreatedAt = now, SortOrder = input.SortOrder ?? nextOrder, IsActive = true };
            Db.IndustryCategories.Add(category);
        }
        else if (input.SortOrder.HasValue)
        {
            category.SortOrder = input.SortOrder.Value;
        }

        category.Name = name;
        category.Icon = CleanIcon(input.Icon);
        category.ShortDescription = Clean(input.ShortDescription);
        category.FullDescription = Clean(input.FullDescription);
        if (input.IsActive.HasValue) category.IsActive = input.IsActive.Value;
        category.UpdatedAt = now;

        var (oldImage, newImage) = await SwapImageAsync(category.ImagePath, image, input.RemoveImage);
        category.ImagePath = newImage ?? (input.RemoveImage ? null : oldImage);

        try
        {
            await Db.SaveChangesAsync();
            if (category.ImagePath != oldImage) PortfolioImageHelper.DeleteImage(_env, oldImage);
        }
        catch (DbUpdateException ex)
        {
            PortfolioImageHelper.DeleteImage(_env, newImage);
            Logger.LogError(ex, "Failed to save industry category {Name}", name);
            return ServerError("Category could not be saved. Please try again.");
        }

        var row = await CategoryRows(Db.IndustryCategories.AsNoTracking().Where(c => c.Id == category.Id)).FirstAsync();
        return Send(id.HasValue ? 200 : 201, new
        {
            Success = true,
            Message = id.HasValue ? "Category updated." : $"Category '{category.Name}' created.",
            Data = ToCategoryDto(row, await PortfolioCountsAsync())
        });
    }

    // ══════════════════════ All items (for the page) ══════════════════════

    [HttpGet("items")]
    public Task<IActionResult> GetItems([FromQuery] int? categoryId, [FromQuery] int? industryId, [FromQuery] string? kind, [FromQuery] string? search,
        [FromQuery] string? type, [FromQuery] string? status)
    {
        var resolved = ResolveKind(kind);
        return ListAsync(resolved, industryId ?? categoryId, search, type, status, !string.IsNullOrWhiteSpace(kind) && resolved == null);
    }

    [HttpGet("items/{id:int}")]
    public Task<IActionResult> GetItem(int id) => GetOneAsync(null, id);

    // ═════════════════════════════ Products ═════════════════════════════

    [HttpGet("products")]
    public Task<IActionResult> GetProducts([FromQuery] int? categoryId, [FromQuery] int? industryId, [FromQuery] string? search, [FromQuery] string? type, [FromQuery] string? status)
        => ListAsync(IndustryItemKinds.Product, industryId ?? categoryId, search, type, status);

    [HttpGet("products/{id:int}")]
    public Task<IActionResult> GetProduct(int id) => GetOneAsync(IndustryItemKinds.Product, id);

    [HttpPost("products")]
    [Consumes(FormTypes, UrlEncoded)]
    public Task<IActionResult> CreateProductForm([FromForm] IndustryProductInput input) => SaveItemAsync(IndustryItemKinds.Product, null, input);

    [HttpPost("products")]
    [Consumes(Json)]
    public Task<IActionResult> CreateProductJson([FromBody] IndustryProductInput input) => SaveItemAsync(IndustryItemKinds.Product, null, input);

    [HttpPut("products/{id:int}")]
    [Consumes(FormTypes, UrlEncoded)]
    public Task<IActionResult> UpdateProductForm(int id, [FromForm] IndustryProductInput input) => SaveItemAsync(IndustryItemKinds.Product, id, input);

    [HttpPut("products/{id:int}")]
    [Consumes(Json)]
    public Task<IActionResult> UpdateProductJson(int id, [FromBody] IndustryProductInput input) => SaveItemAsync(IndustryItemKinds.Product, id, input);

    [HttpDelete("products/{id:int}")]
    public Task<IActionResult> DeleteProduct(int id) => DeleteItemAsync(IndustryItemKinds.Product, id);

    // ═════════════════════════════ Services ═════════════════════════════

    [HttpGet("services")]
    public Task<IActionResult> GetServices([FromQuery] int? categoryId, [FromQuery] int? industryId, [FromQuery] string? search, [FromQuery] string? type, [FromQuery] string? status)
        => ListAsync(IndustryItemKinds.Service, industryId ?? categoryId, search, type, status);

    [HttpGet("services/{id:int}")]
    public Task<IActionResult> GetService(int id) => GetOneAsync(IndustryItemKinds.Service, id);

    [HttpPost("services")]
    [Consumes(FormTypes, UrlEncoded)]
    public Task<IActionResult> CreateServiceForm([FromForm] IndustryServiceInput input) => SaveItemAsync(IndustryItemKinds.Service, null, input);

    [HttpPost("services")]
    [Consumes(Json)]
    public Task<IActionResult> CreateServiceJson([FromBody] IndustryServiceInput input) => SaveItemAsync(IndustryItemKinds.Service, null, input);

    [HttpPut("services/{id:int}")]
    [Consumes(FormTypes, UrlEncoded)]
    public Task<IActionResult> UpdateServiceForm(int id, [FromForm] IndustryServiceInput input) => SaveItemAsync(IndustryItemKinds.Service, id, input);

    [HttpPut("services/{id:int}")]
    [Consumes(Json)]
    public Task<IActionResult> UpdateServiceJson(int id, [FromBody] IndustryServiceInput input) => SaveItemAsync(IndustryItemKinds.Service, id, input);

    [HttpDelete("services/{id:int}")]
    public Task<IActionResult> DeleteService(int id) => DeleteItemAsync(IndustryItemKinds.Service, id);

    // ══════════════════════════ Custom Software ══════════════════════════

    [HttpGet("custom-software")]
    public Task<IActionResult> GetCustomSoftwareList([FromQuery] int? categoryId, [FromQuery] int? industryId, [FromQuery] string? search, [FromQuery] string? type, [FromQuery] string? status)
        => ListAsync(IndustryItemKinds.CustomSoftware, industryId ?? categoryId, search, type, status);

    [HttpGet("custom-software/{id:int}")]
    public Task<IActionResult> GetCustomSoftware(int id) => GetOneAsync(IndustryItemKinds.CustomSoftware, id);

    [HttpPost("custom-software")]
    [Consumes(FormTypes, UrlEncoded)]
    public Task<IActionResult> CreateCustomSoftwareForm([FromForm] IndustryCustomSoftwareInput input) => SaveItemAsync(IndustryItemKinds.CustomSoftware, null, input);

    [HttpPost("custom-software")]
    [Consumes(Json)]
    public Task<IActionResult> CreateCustomSoftwareJson([FromBody] IndustryCustomSoftwareInput input) => SaveItemAsync(IndustryItemKinds.CustomSoftware, null, input);

    [HttpPut("custom-software/{id:int}")]
    [Consumes(FormTypes, UrlEncoded)]
    public Task<IActionResult> UpdateCustomSoftwareForm(int id, [FromForm] IndustryCustomSoftwareInput input) => SaveItemAsync(IndustryItemKinds.CustomSoftware, id, input);

    [HttpPut("custom-software/{id:int}")]
    [Consumes(Json)]
    public Task<IActionResult> UpdateCustomSoftwareJson(int id, [FromBody] IndustryCustomSoftwareInput input) => SaveItemAsync(IndustryItemKinds.CustomSoftware, id, input);

    [HttpDelete("custom-software/{id:int}")]
    public Task<IActionResult> DeleteCustomSoftware(int id) => DeleteItemAsync(IndustryItemKinds.CustomSoftware, id);

    // ═════════════════════════ Item core logic ═════════════════════════

    private async Task<IActionResult> ListAsync(string? kind, int? categoryId, string? search, string? type, string? status, bool badKind = false)
    {
        if (!HasPermission("View")) return Forbidden();
        if (badKind) return ValidationError(new() { ["Kind"] = "Kind must be Product, Service or CustomSoftware." });

        var query = IndustryCatalogService.Products(Db, CurrentUser()).AsNoTracking().Include(p => p.IndustryCategory).AsQueryable();
        if (kind != null) query = query.Where(p => p.Kind == kind);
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
                (p.Features != null && p.Features.ToLower().Contains(term)) ||
                (p.Deliverables != null && p.Deliverables.ToLower().Contains(term)) ||
                (p.Modules != null && p.Modules.ToLower().Contains(term)));
        }

        var items = await query.OrderBy(p => p.SortOrder).ThenBy(p => p.Name).ToListAsync();
        var data = items.Select(ToItemDto).ToList();

        // Portfolio → Product / Service whose Category equals this industry's name are shown here too
        // (read-only; they are edited on their own Portfolio pages). Portfolio items are always "Active".
        bool statusAllowsPortfolio = string.IsNullOrWhiteSpace(status) || string.Equals(status.Trim(), "Active", StringComparison.OrdinalIgnoreCase);
        if (categoryId.HasValue && statusAllowsPortfolio &&
            (kind == null || kind == IndustryItemKinds.Product || kind == IndustryItemKinds.Service))
        {
            var category = await IndustryCatalogService.Categories(Db, CurrentUser()).AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == categoryId.Value);
            if (category != null)
            {
                data.AddRange(await PortfolioItemsAsync(category.Name, kind, search, type));
            }
        }

        return Send(200, new { Success = true, Data = data });
    }

    private async Task<IActionResult> GetOneAsync(string? kind, int id)
    {
        if (!HasPermission("View")) return Forbidden();
        var query = IndustryCatalogService.Products(Db, CurrentUser()).AsNoTracking().Include(p => p.IndustryCategory);
        var item = await query.FirstOrDefaultAsync(p => p.Id == id && (kind == null || p.Kind == kind));
        return item == null
            ? NotFoundError($"{(kind == null ? "Item" : IndustryItemKinds.Label(kind))} not found.")
            : Send(200, new { Success = true, Data = ToItemDto(item) });
    }

    private async Task<IActionResult> SaveItemAsync(string kind, int? id, IndustryItemInputBase? input)
    {
        if (!HasPermission(id.HasValue ? "Edit" : "Create")) return Forbidden();
        if (await CsrfFailedAsync()) return CsrfError();
        if (input == null) return ValidationError(new() { ["_form"] = "Request body is required." });

        var user = CurrentUser();
        if (!IndustryCatalogService.TryGetOwner(user, out var adminId)) return Forbidden();
        var label = IndustryItemKinds.Label(kind);

        IndustryProduct? item = null;
        if (id.HasValue)
        {
            item = await IndustryCatalogService.Products(Db, user).FirstOrDefaultAsync(p => p.Id == id.Value && p.Kind == kind);
            if (item == null) return NotFoundError($"{label} not found.");
        }

        // ---- validation ----
        var errors = new Dictionary<string, string>();
        TaxMaster? selectedTax = null;
        if (input.TaxId.HasValue && input.TaxId.Value > 0)
        {
            var taxes = await ProductLookupHelper.GetDynamicProductTaxesAsync(Db, user);
            selectedTax = taxes.FirstOrDefault(tax => tax.Id == input.TaxId.Value);
            if (selectedTax is null)
                errors["TaxId"] = "Select an active tax available to your company.";
        }

        IndustryCategory? category = null;
        if (input.IndustryCategoryId is not > 0) errors["IndustryCategoryId"] = "Select a category.";
        else
        {
            category = await IndustryCatalogService.Categories(Db, user).FirstOrDefaultAsync(c => c.Id == input.IndustryCategoryId.Value);
            if (category == null) errors["IndustryCategoryId"] = "Category not found.";
        }

        var name = input.Name?.Trim() ?? "";
        if (name.Length == 0) errors["Name"] = $"{label} name is required.";
        else if (name.Length > 200) errors["Name"] = $"{label} name can be at most 200 characters.";

        CheckLength(errors, "ShortDescription", input.ShortDescription, 500);
        CheckLength(errors, "FullDescription", input.FullDescription, 8000);
        CheckLength(errors, "Features", input.Features, 4000);
        CheckLength(errors, "Technologies", input.Technologies, 1000);
        CheckLength(errors, "PricingType", input.PricingType, 50);
        CheckLength(errors, "PricingDetails", input.PricingDetails, 2000);

        var status = input.Status?.Trim();
        if (!string.IsNullOrEmpty(status) && !IndustryCatalogDefaults.Statuses.Contains(status, StringComparer.OrdinalIgnoreCase))
            errors["Status"] = "Status must be Active, Inactive or Draft.";

        switch (input)
        {
            case IndustryProductInput p:
                RequireType(errors, "ProductType", p.ProductType, "Product type");
                CheckLength(errors, "Modules", p.Modules, 4000);
                CheckLength(errors, "Platforms", p.Platforms, 500);
                CheckUrl(errors, "DemoUrl", p.DemoUrl);
                CheckUrl(errors, "LiveUrl", p.LiveUrl);
                CheckPrice(errors, "DevelopmentPrice", p.DevelopmentPrice);
                CheckPrice(errors, "MonthlyMaintenancePrice", p.MonthlyMaintenancePrice);
                CheckPrice(errors, "YearlyMaintenancePrice", p.YearlyMaintenancePrice);
                break;
            case IndustryServiceInput s:
                RequireType(errors, "ServiceType", s.ServiceType, "Service type");
                CheckLength(errors, "Deliverables", s.Deliverables, 4000);
                CheckLength(errors, "DeliveryTime", s.DeliveryTime, 100);
                CheckLength(errors, "SupportPeriod", s.SupportPeriod, 100);
                if (s.RevisionsIncluded is < 0 or > 1000) errors["RevisionsIncluded"] = "Revisions must be between 0 and 1000.";
                CheckUrl(errors, "PortfolioUrl", s.PortfolioUrl);
                CheckPrice(errors, "StartingPrice", s.StartingPrice);
                CheckPrice(errors, "HourlyRate", s.HourlyRate);
                CheckPrice(errors, "MonthlyPrice", s.MonthlyPrice);
                break;
            case IndustryCustomSoftwareInput c:
                RequireType(errors, "SoftwareCategory", c.SoftwareCategory, "Software category");
                CheckLength(errors, "ProjectType", c.ProjectType, 100);
                CheckLength(errors, "Modules", c.Modules, 4000);
                CheckLength(errors, "DeploymentType", c.DeploymentType, 100);
                CheckLength(errors, "Platforms", c.Platforms, 500);
                CheckLength(errors, "UserLimit", c.UserLimit, 100);
                CheckLength(errors, "Integrations", c.Integrations, 1000);
                CheckLength(errors, "DevelopmentTimeline", c.DevelopmentTimeline, 100);
                CheckLength(errors, "LicenseType", c.LicenseType, 50);
                CheckUrl(errors, "DemoUrl", c.DemoUrl);
                CheckUrl(errors, "LiveUrl", c.LiveUrl);
                CheckPrice(errors, "DevelopmentPrice", c.DevelopmentPrice);
                CheckPrice(errors, "MonthlyMaintenancePrice", c.MonthlyMaintenancePrice);
                CheckPrice(errors, "YearlyMaintenancePrice", c.YearlyMaintenancePrice);
                break;
        }

        var (customJson, customError) = ReadCustomFieldsInput(input);
        if (customError != null) errors["CustomFields"] = customError;

        var (image, imageError) = ResolveImage(input.Image, input.ImageBase64, input.ImageFileName);
        if (imageError != null) errors["Image"] = imageError;

        if (errors.Count > 0) return ValidationError(errors);

        // ---- save ----
        var now = DateTime.UtcNow;
        if (item == null)
        {
            var nextOrder = (await Db.IndustryProducts.Where(p => p.IndustryCategoryId == category!.Id).MaxAsync(p => (int?)p.SortOrder) ?? 0) + 1;
            item = new IndustryProduct { AdminId = adminId, Kind = kind, CreatedAt = now, SortOrder = nextOrder };
            Db.IndustryProducts.Add(item);
        }

        item.IndustryCategoryId = category!.Id;
        item.TaxId = selectedTax?.Id;
        item.Name = name;
        item.ShortDescription = Clean(input.ShortDescription);
        item.FullDescription = Clean(input.FullDescription);
        item.Features = Clean(input.Features);
        item.Technologies = JoinComma(input.Technologies);
        item.PricingType = Clean(input.PricingType);
        item.PricingDetails = Clean(input.PricingDetails);
        item.Status = string.IsNullOrWhiteSpace(status)
            ? (id.HasValue ? item.Status : "Active")
            : IndustryCatalogDefaults.Statuses.First(s => string.Equals(s, status, StringComparison.OrdinalIgnoreCase));
        item.CustomFieldsJson = customJson;
        item.UpdatedAt = now;
        ApplyKindFields(item, input);

        var (oldImage, newImage) = await SwapImageAsync(item.ImagePath, image, input.RemoveImage);
        item.ImagePath = newImage ?? (input.RemoveImage ? null : oldImage);

        try
        {
            await Db.SaveChangesAsync();
            if (item.ImagePath != oldImage) PortfolioImageHelper.DeleteImage(_env, oldImage);
        }
        catch (DbUpdateException ex)
        {
            PortfolioImageHelper.DeleteImage(_env, newImage);
            Logger.LogError(ex, "Failed to save industry {Kind} {Name}", kind, name);
            return ServerError($"{label} could not be saved. Please try again.");
        }

        item.IndustryCategory = category;
        return Send(id.HasValue ? 200 : 201, new
        {
            Success = true,
            Message = id.HasValue ? $"{label} updated." : $"{label} '{item.Name}' added to {category.Name}.",
            Data = ToItemDto(item)
        });
    }

    private async Task<IActionResult> DeleteItemAsync(string kind, int id)
    {
        if (!HasPermission("Delete")) return Forbidden();
        if (await CsrfFailedAsync()) return CsrfError();

        var label = IndustryItemKinds.Label(kind);
        var item = await IndustryCatalogService.Products(Db, CurrentUser()).FirstOrDefaultAsync(p => p.Id == id && p.Kind == kind);
        if (item == null) return NotFoundError($"{label} not found.");

        var image = item.ImagePath;
        Db.IndustryProducts.Remove(item);
        try
        {
            await Db.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
        {
            Logger.LogError(ex, "Failed to delete industry {Kind} {Id}", kind, id);
            return ServerError($"{label} could not be deleted. Please try again.");
        }

        PortfolioImageHelper.DeleteImage(_env, image);
        return Send(200, new { Success = true, Message = $"{label} '{item.Name}' deleted." });
    }

    private static void ApplyKindFields(IndustryProduct item, IndustryItemInputBase input)
    {
        // Clear fields that belong to other kinds, then set this kind's fields.
        item.Modules = null; item.Platforms = null; item.DemoUrl = null; item.LiveUrl = null;
        item.DevelopmentPrice = null; item.MonthlyMaintenancePrice = null; item.YearlyMaintenancePrice = null;
        item.DeliveryTime = null; item.RevisionsIncluded = null; item.SupportPeriod = null; item.Deliverables = null;
        item.HourlyRate = null; item.DeploymentType = null; item.ProjectType = null; item.UserLimit = null; item.Integrations = null; item.LicenseType = null;

        switch (input)
        {
            case IndustryProductInput p:
                item.ProductType = p.ProductType!.Trim();
                item.Modules = Clean(p.Modules);
                item.Platforms = JoinComma(p.Platforms);
                item.DemoUrl = NormalizeUrl(p.DemoUrl);
                item.LiveUrl = NormalizeUrl(p.LiveUrl);
                item.DevelopmentPrice = p.DevelopmentPrice;
                item.MonthlyMaintenancePrice = p.MonthlyMaintenancePrice;
                item.YearlyMaintenancePrice = p.YearlyMaintenancePrice;
                break;
            case IndustryServiceInput s:
                item.ProductType = s.ServiceType!.Trim();
                item.Deliverables = Clean(s.Deliverables);
                item.DeliveryTime = Clean(s.DeliveryTime);
                item.RevisionsIncluded = s.RevisionsIncluded;
                item.SupportPeriod = Clean(s.SupportPeriod);
                item.DevelopmentPrice = s.StartingPrice;
                item.HourlyRate = s.HourlyRate;
                item.MonthlyMaintenancePrice = s.MonthlyPrice;
                item.DemoUrl = NormalizeUrl(s.PortfolioUrl);
                break;
            case IndustryCustomSoftwareInput c:
                item.ProductType = c.SoftwareCategory!.Trim();
                item.Modules = Clean(c.Modules);
                item.DeploymentType = Clean(c.DeploymentType);
                item.ProjectType = Clean(c.ProjectType);
                item.Platforms = JoinComma(c.Platforms);
                item.UserLimit = Clean(c.UserLimit);
                item.Integrations = JoinComma(c.Integrations);
                item.DeliveryTime = Clean(c.DevelopmentTimeline);
                item.DevelopmentPrice = c.DevelopmentPrice;
                item.MonthlyMaintenancePrice = c.MonthlyMaintenancePrice;
                item.YearlyMaintenancePrice = c.YearlyMaintenancePrice;
                item.LicenseType = Clean(c.LicenseType);
                item.DemoUrl = NormalizeUrl(c.DemoUrl);
                item.LiveUrl = NormalizeUrl(c.LiveUrl);
                break;
        }
    }

    // ═══════════════════════════════ DTOs ═══════════════════════════════

    private sealed record CategoryRow(IndustryCategory Category, int Total, int Products, int Services, int CustomSoftware);

    private static IQueryable<CategoryRow> CategoryRows(IQueryable<IndustryCategory> query) =>
        query.OrderBy(c => c.SortOrder).ThenBy(c => c.Name)
            .Select(c => new CategoryRow(
                c,
                c.Products.Count,
                c.Products.Count(p => p.Kind == IndustryItemKinds.Product),
                c.Products.Count(p => p.Kind == IndustryItemKinds.Service),
                c.Products.Count(p => p.Kind == IndustryItemKinds.CustomSoftware)));

    // ───────────── Portfolio (Product / Service pages) items linked by category name ─────────────

    private sealed record PortfolioCount(int Products, int Services);

    /// <summary>Portfolio products of the catalog owner (company, or Super Admin's own when Super Admin).</summary>
    private IQueryable<Product> PortfolioProducts()
    {
        // Not shown when the company's subscription plan does not include Portfolio (Product & Service).
        if (!PermissionChecker.IsModuleInCurrentPlan("Product")) return Db.Products.Where(_ => false);
        var user = CurrentUser();
        if (!IndustryCatalogService.TryGetOwner(user, out var adminId)) return Db.Products.Where(_ => false);
        return adminId.HasValue
            ? ProductDataScope.Products(Db, user)
            : Db.Products.Where(p => p.AdminId == null);
    }

    /// <summary>Portfolio services of the catalog owner (company, or Super Admin's own when Super Admin).</summary>
    private IQueryable<PortfolioService> PortfolioServices()
    {
        if (!PermissionChecker.IsModuleInCurrentPlan("Service")) return Db.PortfolioServices.Where(_ => false);
        var user = CurrentUser();
        if (!IndustryCatalogService.TryGetOwner(user, out var adminId)) return Db.PortfolioServices.Where(_ => false);
        return adminId.HasValue
            ? ProductDataScope.Services(Db, user)
            : Db.PortfolioServices.Where(s => s.AdminId == null);
    }

    /// <summary>Number of Portfolio products / services per category name (case-insensitive).</summary>
    private async Task<Dictionary<string, PortfolioCount>> PortfolioCountsAsync()
    {
        var productCats = await PortfolioProducts().AsNoTracking()
            .Where(p => p.Category != null && p.Category != "")
            .GroupBy(p => p.Category!)
            .Select(g => new { Name = g.Key, Count = g.Count() })
            .ToListAsync();
        var serviceCats = await PortfolioServices().AsNoTracking()
            .Where(x => x.Category != null && x.Category != "" && x.Category != "Other")
            .GroupBy(x => x.Category)
            .Select(g => new { Name = g.Key, Count = g.Count() })
            .ToListAsync();

        var map = new Dictionary<string, PortfolioCount>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in productCats)
        {
            var key = p.Name.Trim();
            map[key] = map.TryGetValue(key, out var cur) ? cur with { Products = cur.Products + p.Count } : new PortfolioCount(p.Count, 0);
        }
        foreach (var x in serviceCats)
        {
            var key = x.Name.Trim();
            map[key] = map.TryGetValue(key, out var cur) ? cur with { Services = cur.Services + x.Count } : new PortfolioCount(0, x.Count);
        }
        return map;
    }

    /// <summary>Portfolio products / services whose Category equals the industry name, shaped like industry items.</summary>
    private async Task<List<Dictionary<string, object?>>> PortfolioItemsAsync(string categoryName, string? kind, string? search, string? type)
    {
        var name = (categoryName ?? "").Trim().ToLower();
        var term = string.IsNullOrWhiteSpace(search) ? null : search.Trim().ToLower();
        var typeFilter = string.IsNullOrWhiteSpace(type) ? null : type.Trim();
        var result = new List<Dictionary<string, object?>>();
        if (name.Length == 0) return result;

        if (kind == null || kind == IndustryItemKinds.Product)
        {
            var productQuery = PortfolioProducts().AsNoTracking().Include(p => p.Plans)
                .Where(p => p.Category != null && p.Category.Trim().ToLower() == name);
            if (term != null)
                productQuery = productQuery.Where(p => p.Name.ToLower().Contains(term) || p.Description.ToLower().Contains(term) || p.Features.ToLower().Contains(term));

            foreach (var p in await productQuery.OrderBy(p => p.Name).ToListAsync())
            {
                var productType = string.IsNullOrWhiteSpace(p.ServiceType) ? "Product" : p.ServiceType!;
                if (typeFilter != null && !string.Equals(productType, typeFilter, StringComparison.OrdinalIgnoreCase)) continue;
                var price = ProductLookupHelper.GetStartingPrice(p);
                result.Add(new Dictionary<string, object?>
                {
                    ["Id"] = null,
                    ["PortfolioId"] = p.Id,
                    ["Source"] = "Portfolio",
                    ["ViewUrl"] = Url.Action("Details", "Product", new { id = p.Id }),
                    ["Kind"] = IndustryItemKinds.Product,
                    ["KindLabel"] = "Product",
                    ["CategoryName"] = p.Category,
                    ["Name"] = p.Name,
                    ["Type"] = productType,
                    ["ProductType"] = productType,
                    ["ShortDescription"] = Shorten(p.Description),
                    ["FeatureList"] = IndustryCatalogService.SplitLines(p.Features),
                    ["TechnologyList"] = new List<string>(),
                    ["ImageUrl"] = PortfolioImageHelper.ToImageUrl(Request, p.ImagePath),
                    ["Status"] = "Active",
                    ["DevelopmentPrice"] = price > 0 ? price : p.Price,
                    ["PricingType"] = price > 0 && price != p.Price ? "Starting From" : null
                });
            }
        }

        if (kind == null || kind == IndustryItemKinds.Service)
        {
            var serviceQuery = PortfolioServices().AsNoTracking()
                .Where(x => x.Category != null && x.Category.Trim().ToLower() == name);
            if (term != null)
                serviceQuery = serviceQuery.Where(x => x.ProjectName.ToLower().Contains(term) || x.Description.ToLower().Contains(term) || x.Features.ToLower().Contains(term));

            foreach (var x in await serviceQuery.OrderBy(x => x.ProjectName).ToListAsync())
            {
                if (typeFilter != null && !string.Equals(x.Type, typeFilter, StringComparison.OrdinalIgnoreCase)) continue;
                result.Add(new Dictionary<string, object?>
                {
                    ["Id"] = null,
                    ["PortfolioId"] = x.Id,
                    ["Source"] = "Portfolio",
                    ["ViewUrl"] = Url.Action("Details", "Service", new { id = x.Id }),
                    ["Kind"] = IndustryItemKinds.Service,
                    ["KindLabel"] = "Service",
                    ["CategoryName"] = x.Category,
                    ["Name"] = x.ProjectName,
                    ["Type"] = x.Type,
                    ["ServiceType"] = x.Type,
                    ["ShortDescription"] = Shorten(x.Description),
                    ["FeatureList"] = IndustryCatalogService.SplitLines(x.Features),
                    ["TechnologyList"] = IndustryCatalogService.SplitComma(x.TechStack),
                    ["ImageUrl"] = PortfolioImageHelper.ToImageUrl(Request, x.ImagePath),
                    ["Status"] = "Active",
                    ["StartingPrice"] = x.Price,
                    ["DeliveryTime"] = x.DeliveryTime
                });
            }
        }

        return result;
    }

    private static string? Shorten(string? text, int max = 160)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var t = text.Trim();
        return t.Length <= max ? t : t[..max].TrimEnd() + "…";
    }

    private object ToCategoryDto(CategoryRow row, Dictionary<string, PortfolioCount>? portfolio = null)
    {
        var extra = portfolio != null && portfolio.TryGetValue(row.Category.Name.Trim(), out var pc) ? pc : new PortfolioCount(0, 0);
        return ToCategoryDtoCore(row, extra);
    }

    private object ToCategoryDtoCore(CategoryRow row, PortfolioCount portfolio) => new
    {
        row.Category.Id,
        row.Category.Name,
        row.Category.Icon,
        ImageUrl = PortfolioImageHelper.ToImageUrl(Request, row.Category.ImagePath),
        row.Category.ShortDescription,
        row.Category.FullDescription,
        row.Category.IsActive,
        row.Category.SortOrder,
        ItemCount = row.Total + portfolio.Products + portfolio.Services,
        ProductCount = row.Products + portfolio.Products,
        ServiceCount = row.Services + portfolio.Services,
        CustomSoftwareCount = row.CustomSoftware,
        PortfolioProductCount = portfolio.Products,
        PortfolioServiceCount = portfolio.Services,
        row.Category.CreatedAt,
        row.Category.UpdatedAt
    };

    private Dictionary<string, object?> ToItemDto(IndustryProduct p)
    {
        var dto = new Dictionary<string, object?>
        {
            ["Id"] = p.Id,
            ["Kind"] = p.Kind,
            ["KindLabel"] = IndustryItemKinds.Label(p.Kind),
            ["IndustryCategoryId"] = p.IndustryCategoryId,
            ["CategoryName"] = p.IndustryCategory?.Name,
            ["TaxId"] = p.TaxId,
            ["Name"] = p.Name,
            ["Type"] = p.ProductType,
            ["ShortDescription"] = p.ShortDescription,
            ["FullDescription"] = p.FullDescription,
            ["Features"] = p.Features,
            ["FeatureList"] = IndustryCatalogService.SplitLines(p.Features),
            ["Technologies"] = p.Technologies,
            ["TechnologyList"] = IndustryCatalogService.SplitComma(p.Technologies),
            ["ImageUrl"] = PortfolioImageHelper.ToImageUrl(Request, p.ImagePath),
            ["PricingType"] = p.PricingType,
            ["PricingDetails"] = p.PricingDetails,
            ["Status"] = p.Status,
            ["CustomFields"] = ReadCustomFields(p.CustomFieldsJson),
            ["SortOrder"] = p.SortOrder,
            ["CreatedAt"] = p.CreatedAt,
            ["UpdatedAt"] = p.UpdatedAt
        };

        switch (p.Kind)
        {
            case IndustryItemKinds.Service:
                dto["ServiceType"] = p.ProductType;
                dto["Deliverables"] = p.Deliverables;
                dto["DeliverableList"] = IndustryCatalogService.SplitLines(p.Deliverables);
                dto["DeliveryTime"] = p.DeliveryTime;
                dto["RevisionsIncluded"] = p.RevisionsIncluded;
                dto["SupportPeriod"] = p.SupportPeriod;
                dto["StartingPrice"] = p.DevelopmentPrice;
                dto["HourlyRate"] = p.HourlyRate;
                dto["MonthlyPrice"] = p.MonthlyMaintenancePrice;
                dto["PortfolioUrl"] = p.DemoUrl;
                break;
            case IndustryItemKinds.CustomSoftware:
                dto["SoftwareCategory"] = p.ProductType;
                dto["ProjectType"] = p.ProjectType;
                dto["Modules"] = p.Modules;
                dto["ModuleList"] = IndustryCatalogService.SplitLines(p.Modules);
                dto["DeploymentType"] = p.DeploymentType;
                dto["Platforms"] = p.Platforms;
                dto["PlatformList"] = IndustryCatalogService.SplitComma(p.Platforms);
                dto["UserLimit"] = p.UserLimit;
                dto["Integrations"] = p.Integrations;
                dto["IntegrationList"] = IndustryCatalogService.SplitComma(p.Integrations);
                dto["DevelopmentTimeline"] = p.DeliveryTime;
                dto["DevelopmentPrice"] = p.DevelopmentPrice;
                dto["MonthlyMaintenancePrice"] = p.MonthlyMaintenancePrice;
                dto["YearlyMaintenancePrice"] = p.YearlyMaintenancePrice;
                dto["LicenseType"] = p.LicenseType;
                dto["DemoUrl"] = p.DemoUrl;
                dto["LiveUrl"] = p.LiveUrl;
                break;
            default:
                dto["ProductType"] = p.ProductType;
                dto["Modules"] = p.Modules;
                dto["ModuleList"] = IndustryCatalogService.SplitLines(p.Modules);
                dto["Platforms"] = p.Platforms;
                dto["PlatformList"] = IndustryCatalogService.SplitComma(p.Platforms);
                dto["DemoUrl"] = p.DemoUrl;
                dto["LiveUrl"] = p.LiveUrl;
                dto["DevelopmentPrice"] = p.DevelopmentPrice;
                dto["MonthlyMaintenancePrice"] = p.MonthlyMaintenancePrice;
                dto["YearlyMaintenancePrice"] = p.YearlyMaintenancePrice;
                break;
        }

        return dto;
    }

    // ══════════════════════════════ Helpers ══════════════════════════════

    private static string? ResolveKind(string? kind)
    {
        if (string.IsNullOrWhiteSpace(kind)) return null;
        var k = kind.Trim().Replace(" ", "").Replace("-", "");
        return IndustryItemKinds.All.FirstOrDefault(x => string.Equals(x, k, StringComparison.OrdinalIgnoreCase))
               ?? (string.Equals(k, "products", StringComparison.OrdinalIgnoreCase) ? IndustryItemKinds.Product
                 : string.Equals(k, "services", StringComparison.OrdinalIgnoreCase) ? IndustryItemKinds.Service
                 : null);
    }

    /// <summary>Gets the uploaded image from multipart "Image" or JSON "ImageBase64".</summary>
    private static (IFormFile? File, string? Error) ResolveImage(IFormFile? file, string? base64, string? fileName)
    {
        if (file is { Length: > 0 })
        {
            return (file, PortfolioImageHelper.ValidateImage(file));
        }
        if (string.IsNullOrWhiteSpace(base64)) return (null, null);

        var data = base64.Trim();
        var ext = Path.GetExtension(fileName ?? "").ToLowerInvariant();
        if (data.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            var comma = data.IndexOf(',');
            if (comma < 0) return (null, "Image data is not valid base64.");
            var header = data[..comma].ToLowerInvariant();
            data = data[(comma + 1)..];
            if (string.IsNullOrEmpty(ext))
            {
                ext = header.Contains("image/png") ? ".png"
                    : header.Contains("image/webp") ? ".webp"
                    : header.Contains("image/jpeg") || header.Contains("image/jpg") ? ".jpg"
                    : "";
            }
        }
        if (string.IsNullOrEmpty(ext)) return (null, "Send ImageFileName (e.g. photo.jpg) with the base64 image.");

        byte[] bytes;
        try { bytes = Convert.FromBase64String(data); }
        catch (FormatException) { return (null, "Image data is not valid base64."); }

        var formFile = new FormFile(new MemoryStream(bytes), 0, bytes.Length, "Image", "image" + ext);
        return (formFile, PortfolioImageHelper.ValidateImage(formFile));
    }

    private async Task<(string? OldImage, string? NewImage)> SwapImageAsync(string? current, IFormFile? image, bool remove)
    {
        string? saved = null;
        if (image is { Length: > 0 })
        {
            saved = await PortfolioImageHelper.SaveImageAsync(_env, ImageFolder, image);
        }
        return (current, saved);
    }

    private static (string? Json, string? Error) ReadCustomFieldsInput(IndustryItemInputBase input)
    {
        List<IndustryCustomField>? fields = input.CustomFields;
        if (fields == null && !string.IsNullOrWhiteSpace(input.CustomFieldsJson))
        {
            try
            {
                fields = JsonSerializer.Deserialize<List<IndustryCustomField>>(input.CustomFieldsJson,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            }
            catch (JsonException)
            {
                return (null, "Extra fields could not be read.");
            }
        }
        if (fields == null) return (null, null);

        var cleaned = fields
            .Where(f => f != null)
            .Select(f => new IndustryCustomField { Label = (f.Label ?? "").Trim(), Value = (f.Value ?? "").Trim() })
            .Where(f => f.Label.Length > 0)
            .ToList();
        if (cleaned.Count > MaxCustomFields) return (null, $"At most {MaxCustomFields} extra fields are allowed.");
        if (cleaned.Any(f => f.Label.Length > 100 || f.Value.Length > 1000))
            return (null, "Extra field labels can be 100 and values 1000 characters at most.");
        return (cleaned.Count == 0 ? null : JsonSerializer.Serialize(cleaned), null);
    }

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

    private static void RequireType(Dictionary<string, string> errors, string field, string? value, string label)
    {
        var v = value?.Trim() ?? "";
        if (v.Length == 0) errors[field] = $"{label} is required.";
        else if (v.Length > 50) errors[field] = $"{label} can be at most 50 characters.";
    }

    private static void CheckLength(Dictionary<string, string> errors, string field, string? value, int max)
    {
        if ((value?.Length ?? 0) > max) errors[field] = $"Can be at most {max} characters.";
    }

    private static void CheckPrice(Dictionary<string, string> errors, string field, decimal? value)
    {
        if (value is < 0 or > 9_999_999_999_999m) errors[field] = "Enter an amount of 0 or more.";
    }

    private static void CheckUrl(Dictionary<string, string> errors, string field, string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        var normalized = NormalizeUrl(url)!;
        var ok = normalized.Length <= 2048 &&
                 Uri.TryCreate(normalized, UriKind.Absolute, out var uri) &&
                 (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) &&
                 uri.Host.Contains('.');
        if (!ok) errors[field] = "Enter a valid URL, e.g. www.example.com";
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

    private UserRoleEntry? CurrentUser() => PermissionChecker.GetCurrentUser(Db, User);

    private bool HasPermission(string action) => PermissionChecker.CanPerformAction(Db, User, "Industry", action);

    private IActionResult Forbidden() =>
        Send(403, new { Success = false, Message = "You do not have permission for this action." });

    private IActionResult NotFoundError(string message) => Send(404, new { Success = false, Message = message });

    private IActionResult ValidationError(Dictionary<string, string> errors) =>
        Send(400, new { Success = false, Message = errors.Values.First(), Errors = errors });

    private IActionResult CsrfError() =>
        Send(400, new { Success = false, Message = "Your session expired. Please refresh the page and try again." });

    private IActionResult ServerError(string message) => Send(500, new { Success = false, Message = message });
}
