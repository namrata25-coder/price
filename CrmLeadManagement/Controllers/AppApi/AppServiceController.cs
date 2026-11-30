using CrmLeadManagement.Models;
using CrmLeadManagement.Models.Dtos.App;
using CrmLeadManagement.Security;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CrmLeadManagement.Controllers.AppApi;

/// <summary>
/// Mobile/App JSON REST API for Portfolio Services.
/// Base route: /api/v1/app/services
/// </summary>
[Route("api/v1/app/services")]
[Produces("application/json")]
[Authorize(AuthenticationSchemes = CookieAuthenticationDefaults.AuthenticationScheme + "," + BearerTokenAuthenticationHandler.SchemeName)]
public class AppServiceController : ControllerBase
{
    private const int MaxPageSize = 100;
    private readonly AppDbContext _db;
    private readonly ILogger<AppServiceController> _logger;

    public AppServiceController(AppDbContext db, ILogger<AppServiceController> logger)
    {
        _db = db;
        _logger = logger;
    }

    /// <summary>
    /// GET /api/v1/app/services?search=crm&amp;type=Web&amp;page=1&amp;pageSize=20
    /// Lists the current company's portfolio services, newest first.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] string? search = null,
        [FromQuery] string? type = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        if (!CanPerform("View")) return Forbidden("You do not have permission to view services.");

        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var query = ServicesForCurrentUser().AsNoTracking();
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
                                     s.Type.Contains(term));
        }

        var totalCount = await query.CountAsync();
        var services = await query.OrderByDescending(s => s.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        var result = new AppServiceListDto
        {
            Items = services.Select(ToDto).ToList(),
            Page = page,
            PageSize = pageSize,
            TotalCount = totalCount,
            TotalPages = (int)Math.Ceiling(totalCount / (double)pageSize)
        };
        return Ok(AppApiResponse<AppServiceListDto>.Ok(result, "Services retrieved successfully."));
    }

    /// <summary>GET /api/v1/app/services/5</summary>
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        if (!CanPerform("View")) return Forbidden("You do not have permission to view services.");
        var service = await ServicesForCurrentUser()
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == id);
        if (service == null) return NotFound(AppApiErrorResponse.Fail("Service not found."));

        return Ok(AppApiResponse<AppServiceDto>.Ok(ToDto(service), "Service retrieved successfully."));
    }

    /// <summary>
    /// POST /api/v1/app/services
    /// Body: { "ProjectName": "...", "Type": "Web", "Description": "...", "Features": "Feature 1\nFeature 2", "Price": 999, "DemoLink": "https://www.example.com" }
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] PortfolioServiceInputModel? input)
    {
        if (!CanPerform("Create")) return Forbidden("You do not have permission to create services.");
        if (input == null) return BadRequest(AppApiErrorResponse.Fail("Request body is required."));
        NormalizeInputDemoLink(input);
        if (!TryValidateModel(input)) return ValidationFailure();

        var user = CurrentUser();
        var service = new PortfolioService
        {
            AdminId = PermissionChecker.IsSuperAdmin(user) ? null : user?.GetEffectiveAdminId(),
            ProjectName = input.ProjectName.Trim(),
            Category = "Other",
            Type = input.Type.Trim(),
            Description = input.Description.Trim(),
            Features = CleanFeatures(input.Features),
            Price = input.Price,
            DemoLink = string.IsNullOrWhiteSpace(input.DemoLink) ? null : input.DemoLink.Trim()
        };
        _db.PortfolioServices.Add(service);

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
        {
            _db.Entry(service).State = EntityState.Detached;
            _logger.LogError(ex, "App API: failed to save new service '{ProjectName}'", service.ProjectName);
            return SaveFailure("Service could not be saved to the database. Please try again or contact support.");
        }

        return CreatedAtAction(nameof(GetById), new { id = service.Id },
            AppApiResponse<AppServiceDto>.Ok(ToDto(service), "Service created successfully."));
    }

    /// <summary>PUT /api/v1/app/services/5 (same body as POST)</summary>
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] PortfolioServiceInputModel? input)
    {
        if (!CanPerform("Edit")) return Forbidden("You do not have permission to update services.");
        if (input == null) return BadRequest(AppApiErrorResponse.Fail("Request body is required."));
        NormalizeInputDemoLink(input);
        if (!TryValidateModel(input)) return ValidationFailure();

        var service = await EditableServicesForCurrentUser()
            .FirstOrDefaultAsync(s => s.Id == id);
        if (service == null) return NotFound(AppApiErrorResponse.Fail("Service not found."));

        service.ProjectName = input.ProjectName.Trim();
        service.Type = input.Type.Trim();
        service.Description = input.Description.Trim();
        service.Features = CleanFeatures(input.Features);
        service.Price = input.Price;
        service.DemoLink = string.IsNullOrWhiteSpace(input.DemoLink) ? null : input.DemoLink.Trim();

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
        {
            _logger.LogError(ex, "App API: failed to update service {ServiceId}", id);
            await _db.Entry(service).ReloadAsync();
            return SaveFailure("Service changes could not be saved to the database. Please try again or contact support.");
        }

        return Ok(AppApiResponse<AppServiceDto>.Ok(ToDto(service), "Service updated successfully."));
    }

    /// <summary>DELETE /api/v1/app/services/5</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        if (!CanPerform("Delete")) return Forbidden("You do not have permission to delete services.");
        var service = await EditableServicesForCurrentUser()
            .FirstOrDefaultAsync(s => s.Id == id);
        if (service == null) return NotFound(AppApiErrorResponse.Fail("Service not found."));

        _db.PortfolioServices.Remove(service);

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
        {
            _logger.LogError(ex, "App API: failed to delete service {ServiceId}", id);
            _db.Entry(service).State = EntityState.Unchanged;
            return SaveFailure("Service could not be deleted. Please try again or contact support.");
        }

        return Ok(AppApiResponse.Ok("Service deleted successfully."));
    }

    private UserRoleEntry? CurrentUser() => PermissionChecker.GetCurrentUser(_db, User);

    private bool CanPerform(string action) =>
        PermissionChecker.CanPerformAction(_db, User, "Product", action);

    private IQueryable<PortfolioService> ServicesForCurrentUser() =>
        ProductDataScope.Services(_db, CurrentUser());

    private IQueryable<PortfolioService> EditableServicesForCurrentUser() =>
        ProductDataScope.EditableServices(_db, CurrentUser());

    private IActionResult Forbidden(string message) =>
        StatusCode(StatusCodes.Status403Forbidden, AppApiErrorResponse.Fail(message));

    private IActionResult SaveFailure(string message) =>
        StatusCode(StatusCodes.Status500InternalServerError, AppApiErrorResponse.Fail(message));

    private IActionResult ValidationFailure()
    {
        var errors = ModelState
            .Where(item => item.Value?.Errors.Count > 0)
            .ToDictionary(
                item => item.Key,
                item => item.Value!.Errors
                    .Select(error => string.IsNullOrWhiteSpace(error.ErrorMessage) ? "Invalid value." : error.ErrorMessage)
                    .ToArray());
        return BadRequest(AppApiErrorResponse.Fail("Service validation failed.", errors));
    }

    private static void NormalizeInputDemoLink(PortfolioServiceInputModel input)
    {
        var trimmed = input.DemoLink?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            input.DemoLink = null;
        }
        else if (!trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                 !trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase) &&
                 !trimmed.Contains("://"))
        {
            input.DemoLink = "https://" + trimmed;
        }
        else
        {
            input.DemoLink = trimmed;
        }
    }

    private static string CleanFeatures(string features) =>
        string.Join("\n", SplitFeatures(features));

    private static List<string> SplitFeatures(string? features) =>
        (features ?? "")
            .Split('\n')
            .Select(f => f.Trim())
            .Where(f => f.Length > 0)
            .Distinct()
            .ToList();

    private static AppServiceDto ToDto(PortfolioService service) => new()
    {
        Id = service.Id,
        ProjectName = service.ProjectName,
        Category = service.Category,
        Type = service.Type,
        Description = service.Description,
        Features = service.Features,
        FeatureList = SplitFeatures(service.Features),
        Price = service.Price,
        DemoLink = service.DemoLink
    };
}

public class AppServiceDto
{
    public int Id { get; set; }
    public string ProjectName { get; set; } = "";
    public string Category { get; set; } = "";
    public string Type { get; set; } = "";
    public string Description { get; set; } = "";
    public string Features { get; set; } = "";
    public List<string> FeatureList { get; set; } = new();
    public decimal Price { get; set; }
    public string? DemoLink { get; set; }
}

public class AppServiceListDto
{
    public List<AppServiceDto> Items { get; set; } = new();
    public int Page { get; set; }
    public int PageSize { get; set; }
    public int TotalCount { get; set; }
    public int TotalPages { get; set; }
}
