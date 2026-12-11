using CrmLeadManagement.Models;
using CrmLeadManagement.Security;
using CrmLeadManagement.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CrmLeadManagement.Controllers.Api;

/// <summary>
/// JSON &amp; Multipart REST API for Portfolio Services.
/// Base route: /api/services and /api/service
/// Supports GET, POST (multipart/form-data &amp; JSON), PUT (multipart/form-data &amp; JSON), DELETE.
/// </summary>
[ApiController]
[Route("api/services")]
[Route("api/service")]
[Produces("application/json")]
[Authorize(AuthenticationSchemes = CookieAuthenticationDefaults.AuthenticationScheme + "," + BearerTokenAuthenticationHandler.SchemeName)]
public class ServicesApiController : ControllerBase
{
    private const int DefaultPageSize = 20;
    private const int MaxPageSize = 100;

    private readonly AppDbContext _db;
    private readonly ILogger<ServicesApiController> _logger;
    private readonly IWebHostEnvironment _env;

    public ServicesApiController(AppDbContext db, ILogger<ServicesApiController> logger, IWebHostEnvironment env)
    {
        _db = db;
        _logger = logger;
        _env = env;
    }

    /// <summary>
    /// GET /api/services?search=app&amp;type=Web&amp;page=1&amp;pageSize=20
    /// Returns the paginated list of services including ImagePath and ImageUrl.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] string? search = null,
        [FromQuery] string? type = null,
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

            var query = ServicesForCurrentUser().AsNoTracking();

            var filterIndustryId = industryId ?? categoryId;
            if (filterIndustryId.HasValue)
            {
                var catName = await IndustryCatalogService.Categories(_db, CurrentUser())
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
                    query = query.Where(s => s.Category != null && s.Category.Trim().ToLower() == normalized);
                }
            }

            if (!string.IsNullOrWhiteSpace(type))
            {
                var t = type.Trim();
                query = query.Where(s => s.Type == t);
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                query = query.Where(s => s.ProjectName.Contains(term) ||
                                         s.Description.Contains(term) ||
                                         s.Features.Contains(term) ||
                                         s.Category.Contains(term));
            }

            var totalCount = await query.CountAsync();
            var totalPages = (int)Math.Ceiling(totalCount / (double)pageSize);

            var services = await query.OrderByDescending(s => s.Id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return Ok(new
            {
                success = true,
                message = "Services retrieved successfully.",
                totalCount,
                page,
                pageSize,
                totalPages,
                data = services.Select(ToDto).ToList()
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "GET /api/services failed");
            return StatusCode(500, new { success = false, message = "Failed to retrieve services", error = ex.Message });
        }
    }

    /// <summary>
    /// GET /api/services/{id}
    /// Returns a single service by ID including ImagePath and ImageUrl.
    /// </summary>
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        try
        {
            if (!HasPermission("View"))
                return Forbid();

            var service = await FindService(id);
            if (service == null)
                return NotFound(new { success = false, message = $"Service with ID {id} not found." });

            return Ok(new
            {
                success = true,
                message = "Service details retrieved.",
                data = ToDto(service)
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "GET /api/services/{Id} failed", id);
            return StatusCode(500, new { success = false, message = "Failed to retrieve service", error = ex.Message });
        }
    }

    /// <summary>POST /api/services (multipart/form-data with image upload)</summary>
    [HttpPost]
    [Consumes("multipart/form-data")]
    public Task<IActionResult> CreateFromForm([FromForm] ServiceApiRequestModel? model) => CreateCoreAsync(model);

    /// <summary>POST /api/services (application/json)</summary>
    [HttpPost]
    [Consumes("application/json")]
    public Task<IActionResult> CreateFromJson([FromBody] ServiceApiRequestModel? model) => CreateCoreAsync(model);

    /// <summary>PUT /api/services/{id} (multipart/form-data with optional image upload)</summary>
    [HttpPut("{id:int}")]
    [Consumes("multipart/form-data")]
    public Task<IActionResult> UpdateFromForm(int id, [FromForm] ServiceApiRequestModel? model) => UpdateCoreAsync(id, model);

    /// <summary>PUT /api/services/{id} (application/json)</summary>
    [HttpPut("{id:int}")]
    [Consumes("application/json")]
    public Task<IActionResult> UpdateFromJson(int id, [FromBody] ServiceApiRequestModel? model) => UpdateCoreAsync(id, model);

    /// <summary>DELETE /api/services/{id}</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        try
        {
            if (!HasPermission("Delete"))
                return Forbid();

            var service = await FindEditableService(id);
            if (service == null)
                return NotFound(new { success = false, message = $"Service with ID {id} not found." });

            var imagePath = service.ImagePath;
            _db.PortfolioServices.Remove(service);
            await _db.SaveChangesAsync();

            PortfolioImageHelper.DeleteImage(_env, imagePath);

            return Ok(new
            {
                success = true,
                message = "Service deleted successfully."
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "DELETE /api/services/{Id} failed", id);
            return StatusCode(500, new { success = false, message = "Failed to delete service", error = ex.Message });
        }
    }

    private async Task<IActionResult> CreateCoreAsync(ServiceApiRequestModel? model)
    {
        try
        {
            if (!HasPermission("Create"))
                return Forbid();

            if (model == null || string.IsNullOrWhiteSpace(model.ProjectName))
                return BadRequest(new { success = false, message = "Project Name is required." });

            if (string.IsNullOrWhiteSpace(model.Type) ||
                (!string.Equals(model.Type.Trim(), "Web", StringComparison.OrdinalIgnoreCase) &&
                 !string.Equals(model.Type.Trim(), "App", StringComparison.OrdinalIgnoreCase) &&
                 !string.Equals(model.Type.Trim(), "Both", StringComparison.OrdinalIgnoreCase)))
                return BadRequest(new { success = false, message = "Type must be 'Web', 'App', or 'Both'." });

            var file = PortfolioImageHelper.PickFile(model.Image, model.File, Request);
            var imageError = PortfolioImageHelper.ValidateImage(file);
            if (imageError != null)
                return BadRequest(new { success = false, message = imageError });

            string? imagePath = file != null
                ? await PortfolioImageHelper.SaveImageAsync(_env, "services", file)
                : (string.IsNullOrWhiteSpace(model.ImagePath) ? null : model.ImagePath.Trim());

            var user = CurrentUser();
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
            var service = new PortfolioService
            {
                AdminId = PermissionChecker.IsSuperAdmin(user) ? null : user?.GetEffectiveAdminId(),
                ProjectName = model.ProjectName.Trim(),
                Category = string.IsNullOrWhiteSpace(resolvedCategory) ? "Other" : resolvedCategory.Trim(),
                Type = model.Type.Trim(),
                Description = (model.Description ?? "").Trim(),
                Features = CleanFeatures(model.Features ?? ""),
                Price = model.Price ?? 0m,
                DemoLink = NormalizeUrl(model.DemoLink),
                ImagePath = imagePath
            };

            _db.PortfolioServices.Add(service);
            await _db.SaveChangesAsync();

            return StatusCode(201, new
            {
                success = true,
                message = "Service created successfully.",
                data = ToDto(service)
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "POST /api/services failed");
            return StatusCode(500, new { success = false, message = "Failed to create service", error = ex.Message });
        }
    }

    private async Task<IActionResult> UpdateCoreAsync(int id, ServiceApiRequestModel? model)
    {
        try
        {
            if (!HasPermission("Edit"))
                return Forbid();

            var service = await FindEditableService(id);
            if (service == null)
                return NotFound(new { success = false, message = $"Service with ID {id} not found." });

            if (model == null)
                return BadRequest(new { success = false, message = "Invalid service update payload." });

            if (!string.IsNullOrWhiteSpace(model.ProjectName))
                service.ProjectName = model.ProjectName.Trim();

            if (!string.IsNullOrWhiteSpace(model.Type))
                service.Type = model.Type.Trim();

            var requestedIndustryId = model.IndustryId ?? model.IndustryCategoryId;
            if (requestedIndustryId is > 0)
            {
                var industryCat = await IndustryCatalogService.Categories(_db, CurrentUser())
                    .AsNoTracking()
                    .FirstOrDefaultAsync(c => c.Id == requestedIndustryId.Value);
                if (industryCat == null)
                    return BadRequest(new { success = false, message = "Industry category not found." });
                service.Category = industryCat.Name.Trim();
            }
            else if (model.Category != null)
                service.Category = model.Category.Trim();

            if (model.Description != null)
                service.Description = model.Description.Trim();

            if (model.Features != null)
                service.Features = CleanFeatures(model.Features);

            if (model.Price.HasValue && model.Price.Value >= 0)
                service.Price = model.Price.Value;

            if (model.DemoLink != null)
                service.DemoLink = NormalizeUrl(model.DemoLink);

            var file = PortfolioImageHelper.PickFile(model.Image, model.File, Request);
            if (file != null)
            {
                var imageError = PortfolioImageHelper.ValidateImage(file);
                if (imageError != null)
                    return BadRequest(new { success = false, message = imageError });

                PortfolioImageHelper.DeleteImage(_env, service.ImagePath);
                service.ImagePath = await PortfolioImageHelper.SaveImageAsync(_env, "services", file);
            }
            else if (!string.IsNullOrWhiteSpace(model.ImagePath))
            {
                service.ImagePath = model.ImagePath.Trim();
            }

            await _db.SaveChangesAsync();

            return Ok(new
            {
                success = true,
                message = "Service updated successfully.",
                data = ToDto(service)
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "PUT /api/services/{Id} failed", id);
            return StatusCode(500, new { success = false, message = "Failed to update service", error = ex.Message });
        }
    }

    private UserRoleEntry? CurrentUser() => PermissionChecker.GetCurrentUser(_db, User);

    private bool HasPermission(string action) =>
        PermissionChecker.CanPerformAction(_db, User, "Service", action);

    private IQueryable<PortfolioService> ServicesForCurrentUser() =>
        ProductDataScope.Services(_db, CurrentUser());

    private async Task<PortfolioService?> FindService(int id) =>
        await ServicesForCurrentUser().FirstOrDefaultAsync(s => s.Id == id);

    private async Task<PortfolioService?> FindEditableService(int id) =>
        await ProductDataScope.EditableServices(_db, CurrentUser()).FirstOrDefaultAsync(s => s.Id == id);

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

    private ServiceResponseDto ToDto(PortfolioService s) => new()
    {
        Id = s.Id,
        AdminId = s.AdminId,
        ProjectName = s.ProjectName,
        Category = s.Category,
        Type = s.Type,
        Description = s.Description,
        Features = s.Features,
        FeatureList = SplitFeatures(s.Features),
        Price = s.Price,
        DemoLink = s.DemoLink,
        ImagePath = s.ImagePath,
        ImageUrl = PortfolioImageHelper.ToImageUrl(Request, s.ImagePath)
    };
}

public class ServiceApiRequestModel
{
    public string ProjectName { get; set; } = "";
    public string Type { get; set; } = "Web";
    public string? Category { get; set; } = "Other";
    public int? IndustryId { get; set; }
    public int? IndustryCategoryId { get; set; }
    public string? Description { get; set; }
    public string? Features { get; set; }
    public decimal? Price { get; set; }
    public string? DemoLink { get; set; }
    public string? ImagePath { get; set; }
    public IFormFile? Image { get; set; }
    public IFormFile? File { get; set; }
}

public class ServiceResponseDto
{
    public int Id { get; set; }
    public int? AdminId { get; set; }
    public string ProjectName { get; set; } = "";
    public string Category { get; set; } = "";
    public string Type { get; set; } = "";
    public string Description { get; set; } = "";
    public string Features { get; set; } = "";
    public List<string> FeatureList { get; set; } = new();
    public decimal Price { get; set; }
    public string? DemoLink { get; set; }
    public string? ImagePath { get; set; }
    public string? ImageUrl { get; set; }
}
