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
/// Mobile/App JSON &amp; Multipart REST API for Industry Demo Links.
/// Base route: /api/v1/app/industry or /api/v1/app/industries
/// Supports GET, POST (multipart/form-data &amp; JSON), PUT (multipart/form-data &amp; JSON), DELETE.
/// </summary>
[ApiController]
[Route("api/v1/app/industry")]
[Route("api/v1/app/industries")]
[Produces("application/json")]
[Authorize(AuthenticationSchemes = CookieAuthenticationDefaults.AuthenticationScheme + "," + BearerTokenAuthenticationHandler.SchemeName)]
public class AppIndustryController : ControllerBase
{
    private const int MaxPageSize = 100;
    private readonly AppDbContext _db;
    private readonly ILogger<AppIndustryController> _logger;
    private readonly IWebHostEnvironment _env;

    public AppIndustryController(AppDbContext db, ILogger<AppIndustryController> logger, IWebHostEnvironment env)
    {
        _db = db;
        _logger = logger;
        _env = env;
    }

    /// <summary>GET /api/v1/app/industry/categories</summary>
    [HttpGet("categories")]
    public async Task<IActionResult> GetCategories()
    {
        var categories = await ProductLookupHelper.GetDynamicCategoriesAsync(_db, CurrentUser());
        return Ok(AppApiResponse<IReadOnlyList<string>>.Ok(categories, "Categories retrieved successfully."));
    }

    /// <summary>
    /// GET /api/v1/app/industry?category=Food&amp;search=demo&amp;page=1&amp;pageSize=20
    /// Lists industry demo links for current tenant including ImagePath and ImageUrl.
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
        var categories = await ProductLookupHelper.GetDynamicCategoriesAsync(_db, currentUser);
        var result = new AppIndustryListDto
        {
            Items = links.Select(l => ToDto(l, currentUser)).ToList(),
            Categories = categories.ToList(),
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

    /// <summary>POST /api/v1/app/industry (multipart/form-data with image upload)</summary>
    [HttpPost]
    [Consumes("multipart/form-data")]
    public Task<IActionResult> CreateFromForm([FromForm] AppIndustryInputModel? input) => CreateCoreAsync(input);

    /// <summary>POST /api/v1/app/industry (application/json)</summary>
    [HttpPost]
    [Consumes("application/json")]
    public Task<IActionResult> CreateFromJson([FromBody] AppIndustryInputModel? input) => CreateCoreAsync(input);

    /// <summary>PUT /api/v1/app/industry/5 (multipart/form-data with optional image upload)</summary>
    [HttpPut("{id:int}")]
    [Consumes("multipart/form-data")]
    public Task<IActionResult> UpdateFromForm(int id, [FromForm] AppIndustryInputModel? input) => UpdateCoreAsync(id, input);

    /// <summary>PUT /api/v1/app/industry/5 (application/json)</summary>
    [HttpPut("{id:int}")]
    [Consumes("application/json")]
    public Task<IActionResult> UpdateFromJson(int id, [FromBody] AppIndustryInputModel? input) => UpdateCoreAsync(id, input);

    /// <summary>DELETE /api/v1/app/industry/5</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        if (!CanPerform("Delete")) return Forbidden("You do not have permission to delete industry links.");
        var link = await EditableIndustryLinksForCurrentUser()
            .FirstOrDefaultAsync(i => i.Id == id);
        if (link == null) return NotFound(AppApiErrorResponse.Fail("Industry demo link not found or access denied."));

        var imagePath = link.ImagePath;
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

        PortfolioImageHelper.DeleteImage(_env, imagePath);
        return Ok(AppApiResponse.Ok("Industry demo link deleted successfully."));
    }

    private async Task<IActionResult> CreateCoreAsync(AppIndustryInputModel? input)
    {
        if (!CanPerform("Create")) return Forbidden("You do not have permission to create industry links.");
        if (input == null) return BadRequest(AppApiErrorResponse.Fail("Request body is required."));

        if (string.IsNullOrWhiteSpace(input.Category))
            return BadRequest(AppApiErrorResponse.Fail("Category is required."));

        if (string.IsNullOrWhiteSpace(input.DemoLink))
            return BadRequest(AppApiErrorResponse.Fail("Demo Link is required."));

        NormalizeInputDemoLink(input);

        var resolvedCategory = await ResolveCategoryAsync(input.Category);
        if (resolvedCategory == null)
            return BadRequest(AppApiErrorResponse.Fail("Invalid category."));

        var file = PortfolioImageHelper.PickFile(input.Image, input.File, Request);
        var imageError = PortfolioImageHelper.ValidateImage(file);
        if (imageError != null) return BadRequest(AppApiErrorResponse.Fail(imageError));

        string? imagePath = file != null
            ? await PortfolioImageHelper.SaveImageAsync(_env, "industries", file)
            : (string.IsNullOrWhiteSpace(input.ImagePath) ? null : input.ImagePath.Trim());

        var user = CurrentUser();
        var link = new IndustryDemoLink
        {
            AdminId = PermissionChecker.IsSuperAdmin(user) ? null : user?.GetEffectiveAdminId(),
            Category = resolvedCategory,
            DemoLink = input.DemoLink.Trim(),
            ImagePath = imagePath
        };

        _db.IndustryDemoLinks.Add(link);

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
        {
            _db.Entry(link).State = EntityState.Detached;
            if (file != null) PortfolioImageHelper.DeleteImage(_env, imagePath);
            _logger.LogError(ex, "App API: failed to save industry demo link for {Category}", link.Category);
            return SaveFailure("Industry demo link could not be saved to the database. Please try again.");
        }

        return CreatedAtAction(nameof(GetById), new { id = link.Id },
            AppApiResponse<AppIndustryDto>.Ok(ToDto(link, user), "Industry demo link created successfully."));
    }

    private async Task<IActionResult> UpdateCoreAsync(int id, AppIndustryInputModel? input)
    {
        if (!CanPerform("Edit")) return Forbidden("You do not have permission to update industry links.");
        if (input == null) return BadRequest(AppApiErrorResponse.Fail("Request body is required."));

        var link = await EditableIndustryLinksForCurrentUser()
            .FirstOrDefaultAsync(i => i.Id == id);
        if (link == null) return NotFound(AppApiErrorResponse.Fail("Industry demo link not found or access denied."));

        if (!string.IsNullOrWhiteSpace(input.Category))
        {
            var resolvedCategory = await ResolveCategoryAsync(input.Category);
            if (resolvedCategory != null)
                link.Category = resolvedCategory;
        }

        if (!string.IsNullOrWhiteSpace(input.DemoLink))
        {
            NormalizeInputDemoLink(input);
            link.DemoLink = input.DemoLink.Trim();
        }

        var file = PortfolioImageHelper.PickFile(input.Image, input.File, Request);
        if (file != null)
        {
            var imageError = PortfolioImageHelper.ValidateImage(file);
            if (imageError != null) return BadRequest(AppApiErrorResponse.Fail(imageError));

            PortfolioImageHelper.DeleteImage(_env, link.ImagePath);
            link.ImagePath = await PortfolioImageHelper.SaveImageAsync(_env, "industries", file);
        }
        else if (!string.IsNullOrWhiteSpace(input.ImagePath))
        {
            link.ImagePath = input.ImagePath.Trim();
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

    private UserRoleEntry? CurrentUser() => PermissionChecker.GetCurrentUser(_db, User);

    private bool CanPerform(string action) =>
        PermissionChecker.CanPerformAction(_db, User, "Industry", action);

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

    private async Task<string?> ResolveCategoryAsync(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var trimmed = input.Trim();
        var categories = await ProductLookupHelper.GetDynamicCategoriesAsync(_db, CurrentUser());
        return categories.FirstOrDefault(c => string.Equals(c, trimmed, StringComparison.OrdinalIgnoreCase)) ?? trimmed;
    }

    private AppIndustryDto ToDto(IndustryDemoLink l, UserRoleEntry? user) => new()
    {
        Id = l.Id,
        AdminId = l.AdminId,
        Category = l.Category,
        DemoLink = l.DemoLink,
        ImagePath = l.ImagePath,
        ImageUrl = PortfolioImageHelper.ToImageUrl(Request, l.ImagePath),
        CanEdit = ProductDataScope.CanModify(user, l.AdminId)
    };
}

public class AppIndustryDto
{
    public int Id { get; set; }
    public int? AdminId { get; set; }
    public string Category { get; set; } = "";
    public string DemoLink { get; set; } = "";
    public string? ImagePath { get; set; }
    public string? ImageUrl { get; set; }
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
    public string? ImagePath { get; set; }
    public IFormFile? Image { get; set; }
    public IFormFile? File { get; set; }
}
