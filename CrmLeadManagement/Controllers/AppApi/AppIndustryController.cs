using CrmLeadManagement.Models;
using CrmLeadManagement.Models.Dtos.App;
using CrmLeadManagement.Security;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CrmLeadManagement.Controllers.AppApi;

/// <summary>
/// Mobile/App JSON REST API for Industry Demo Links.
/// Base route: /api/v1/app/industry or /api/v1/app/industries
/// </summary>
[Route("api/v1/app/industry")]
[Route("api/v1/app/industries")]
[Produces("application/json")]
[Authorize(AuthenticationSchemes = CookieAuthenticationDefaults.AuthenticationScheme + "," + BearerTokenAuthenticationHandler.SchemeName)]
public class AppIndustryController : ControllerBase
{
    private const int MaxPageSize = 100;
    private readonly AppDbContext _db;
    private readonly ILogger<AppIndustryController> _logger;

    public AppIndustryController(AppDbContext db, ILogger<AppIndustryController> logger)
    {
        _db = db;
        _logger = logger;
    }

    /// <summary>
    /// GET /api/v1/app/industry/categories
    /// Returns the standard list of industry categories.
    /// </summary>
    [HttpGet("categories")]
    public IActionResult GetCategories()
    {
        return Ok(AppApiResponse<IReadOnlyList<string>>.Ok(IndustryCategories.All, "Categories retrieved successfully."));
    }

    /// <summary>
    /// GET /api/v1/app/industry?category=Food&amp;search=demo&amp;page=1&amp;pageSize=20
    /// Lists industry demo links for current tenant.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] string? category = null,
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        if (!CanPerform("View")) return Forbidden("You do not have permission to view industry links.");

        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var query = IndustryLinksForCurrentUser().AsNoTracking();

        if (!string.IsNullOrWhiteSpace(category))
        {
            var cat = category.Trim();
            query = query.Where(i => i.Category == cat);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(i => i.Category.Contains(term) || i.DemoLink.Contains(term));
        }

        var totalCount = await query.CountAsync();
        var links = await query.OrderBy(i => i.Category)
            .ThenByDescending(i => i.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        var currentUser = CurrentUser();
        var result = new AppIndustryListDto
        {
            Items = links.Select(l => ToDto(l, currentUser)).ToList(),
            Categories = IndustryCategories.All.ToList(),
            Page = page,
            PageSize = pageSize,
            TotalCount = totalCount,
            TotalPages = (int)Math.Ceiling(totalCount / (double)pageSize)
        };

        return Ok(AppApiResponse<AppIndustryListDto>.Ok(result, "Industry demo links retrieved successfully."));
    }

    /// <summary>GET /api/v1/app/industry/5</summary>
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        if (!CanPerform("View")) return Forbidden("You do not have permission to view industry links.");
        var link = await IndustryLinksForCurrentUser()
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == id);
        if (link == null) return NotFound(AppApiErrorResponse.Fail("Industry demo link not found."));

        return Ok(AppApiResponse<AppIndustryDto>.Ok(ToDto(link, CurrentUser()), "Industry demo link retrieved successfully."));
    }

    /// <summary>
    /// POST /api/v1/app/industry
    /// Body: { "Category": "Food", "DemoLink": "https://example.com" }
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] AppIndustryInputModel? input)
    {
        if (!CanPerform("Create")) return Forbidden("You do not have permission to create industry links.");
        if (input == null) return BadRequest(AppApiErrorResponse.Fail("Request body is required."));

        if (string.IsNullOrWhiteSpace(input.Category))
            return BadRequest(AppApiErrorResponse.Fail("Category is required."));

        if (string.IsNullOrWhiteSpace(input.DemoLink))
            return BadRequest(AppApiErrorResponse.Fail("Demo Link is required."));

        NormalizeInputDemoLink(input);

        var resolvedCategory = ResolveCategory(input.Category);
        if (resolvedCategory == null)
            return BadRequest(AppApiErrorResponse.Fail("Invalid category."));

        var user = CurrentUser();
        var link = new IndustryDemoLink
        {
            AdminId = PermissionChecker.IsSuperAdmin(user) ? null : user?.GetEffectiveAdminId(),
            Category = resolvedCategory,
            DemoLink = input.DemoLink.Trim()
        };

        _db.IndustryDemoLinks.Add(link);

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
        {
            _db.Entry(link).State = EntityState.Detached;
            _logger.LogError(ex, "App API: failed to save industry demo link for {Category}", link.Category);
            return SaveFailure("Industry demo link could not be saved to the database. Please try again.");
        }

        return CreatedAtAction(nameof(GetById), new { id = link.Id },
            AppApiResponse<AppIndustryDto>.Ok(ToDto(link, user), "Industry demo link created successfully."));
    }

    /// <summary>PUT /api/v1/app/industry/5</summary>
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] AppIndustryInputModel? input)
    {
        if (!CanPerform("Edit")) return Forbidden("You do not have permission to update industry links.");
        if (input == null) return BadRequest(AppApiErrorResponse.Fail("Request body is required."));

        var link = await EditableIndustryLinksForCurrentUser()
            .FirstOrDefaultAsync(i => i.Id == id);
        if (link == null) return NotFound(AppApiErrorResponse.Fail("Industry demo link not found or access denied."));

        if (!string.IsNullOrWhiteSpace(input.Category))
        {
            var resolvedCategory = ResolveCategory(input.Category);
            if (resolvedCategory != null)
                link.Category = resolvedCategory;
        }

        if (!string.IsNullOrWhiteSpace(input.DemoLink))
        {
            NormalizeInputDemoLink(input);
            link.DemoLink = input.DemoLink.Trim();
        }

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
        {
            _logger.LogError(ex, "App API: failed to update industry demo link {LinkId}", id);
            await _db.Entry(link).ReloadAsync();
            return SaveFailure("Industry demo link changes could not be saved to the database.");
        }

        return Ok(AppApiResponse<AppIndustryDto>.Ok(ToDto(link, CurrentUser()), "Industry demo link updated successfully."));
    }

    /// <summary>DELETE /api/v1/app/industry/5</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        if (!CanPerform("Delete")) return Forbidden("You do not have permission to delete industry links.");
        var link = await EditableIndustryLinksForCurrentUser()
            .FirstOrDefaultAsync(i => i.Id == id);
        if (link == null) return NotFound(AppApiErrorResponse.Fail("Industry demo link not found or access denied."));

        _db.IndustryDemoLinks.Remove(link);

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
        {
            _logger.LogError(ex, "App API: failed to delete industry demo link {LinkId}", id);
            _db.Entry(link).State = EntityState.Unchanged;
            return SaveFailure("Industry demo link could not be deleted. Please try again.");
        }

        return Ok(AppApiResponse.Ok("Industry demo link deleted successfully."));
    }

    private UserRoleEntry? CurrentUser() => PermissionChecker.GetCurrentUser(_db, User);

    private bool CanPerform(string action) =>
        PermissionChecker.CanPerformAction(_db, User, "Product", action);

    private IQueryable<IndustryDemoLink> IndustryLinksForCurrentUser() =>
        ProductDataScope.IndustryLinks(_db, CurrentUser());

    private IQueryable<IndustryDemoLink> EditableIndustryLinksForCurrentUser() =>
        ProductDataScope.EditableIndustryLinks(_db, CurrentUser());

    private IActionResult Forbidden(string message) =>
        StatusCode(StatusCodes.Status403Forbidden, AppApiErrorResponse.Fail(message));

    private IActionResult SaveFailure(string message) =>
        StatusCode(StatusCodes.Status500InternalServerError, AppApiErrorResponse.Fail(message));

    private static void NormalizeInputDemoLink(AppIndustryInputModel input)
    {
        var trimmed = input.DemoLink?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            input.DemoLink = string.Empty;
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

    private static string? ResolveCategory(string? input) =>
        IndustryCategories.All.FirstOrDefault(c => string.Equals(c, input?.Trim(), StringComparison.OrdinalIgnoreCase))
        ?? (string.IsNullOrWhiteSpace(input) ? null : input.Trim());

    private static AppIndustryDto ToDto(IndustryDemoLink l, UserRoleEntry? user) => new()
    {
        Id = l.Id,
        AdminId = l.AdminId,
        Category = l.Category,
        DemoLink = l.DemoLink,
        CanEdit = ProductDataScope.CanModify(user, l.AdminId)
    };
}

public class AppIndustryDto
{
    public int Id { get; set; }
    public int? AdminId { get; set; }
    public string Category { get; set; } = "";
    public string DemoLink { get; set; } = "";
    public bool CanEdit { get; set; }
}

public class AppIndustryListDto
{
    public List<AppIndustryDto> Items { get; set; } = new();
    public List<string> Categories { get; set; } = new();
    public int Page { get; set; }
    public int PageSize { get; set; }
    public int TotalCount { get; set; }
    public int TotalPages { get; set; }
}

public class AppIndustryInputModel
{
    public string Category { get; set; } = "";
    public string DemoLink { get; set; } = "";
}
