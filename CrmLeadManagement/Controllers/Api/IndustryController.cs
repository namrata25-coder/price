using CrmLeadManagement.Models;
using CrmLeadManagement.Security;
using CrmLeadManagement.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CrmLeadManagement.Controllers.Api;

/// <summary>
/// JSON &amp; Multipart REST API for Industry Demo Links.
/// Base route: /api/industry and /api/industries
/// Supports GET, POST (multipart/form-data &amp; JSON), PUT (multipart/form-data &amp; JSON), DELETE.
/// </summary>
[ApiController]
[Route("api/industry")]
[Route("api/industries")]
[Produces("application/json")]
[Authorize(AuthenticationSchemes = CookieAuthenticationDefaults.AuthenticationScheme + "," + BearerTokenAuthenticationHandler.SchemeName)]
public class IndustryApiController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ILogger<IndustryApiController> _logger;
    private readonly IWebHostEnvironment _env;

    public IndustryApiController(AppDbContext db, ILogger<IndustryApiController> logger, IWebHostEnvironment env)
    {
        _db = db;
        _logger = logger;
        _env = env;
    }

    /// <summary>GET /api/industry/categories</summary>
    [HttpGet("categories")]
    public async Task<IActionResult> GetCategories()
    {
        var categories = await ProductLookupHelper.GetDynamicCategoriesAsync(
            _db,
            PermissionChecker.GetCurrentUser(_db, User));
        return Ok(new
        {
            success = true,
            data = categories
        });
    }

    /// <summary>
    /// GET /api/industry?category=Food&amp;search=demo
    /// Returns the list of industry demo links including ImagePath and ImageUrl.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] string? category = null,
        [FromQuery] string? search = null)
    {
        try
        {
            if (!HasPermission("View"))
                return Forbid();

            var query = IndustryDemoLinksForCurrentUser().AsNoTracking();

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

            var links = await query.OrderBy(i => i.Category).ThenByDescending(i => i.Id).ToListAsync();
            var categories = await ProductLookupHelper.GetDynamicCategoriesAsync(
                _db,
                PermissionChecker.GetCurrentUser(_db, User));

            return Ok(new
            {
                success = true,
                message = "Industry demo links retrieved.",
                totalCount = links.Count,
                categories = categories,
                data = links.Select(ToDto).ToList()
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "GET /api/industry failed");
            return StatusCode(500, new { success = false, message = "Failed to retrieve industry demo links", error = ex.Message });
        }
    }

    /// <summary>
    /// GET /api/industry/{id}
    /// Returns a single industry demo link by ID including ImagePath and ImageUrl.
    /// </summary>
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        try
        {
            if (!HasPermission("View"))
                return Forbid();

            var link = await FindDemoLink(id);
            if (link == null)
                return NotFound(new { success = false, message = $"Industry demo link with ID {id} not found." });

            return Ok(new
            {
                success = true,
                message = "Industry demo link retrieved.",
                data = ToDto(link)
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "GET /api/industry/{Id} failed", id);
            return StatusCode(500, new { success = false, message = "Failed to retrieve industry demo link", error = ex.Message });
        }
    }

    /// <summary>POST /api/industry (multipart/form-data with image upload)</summary>
    [HttpPost]
    [Consumes("multipart/form-data")]
    public Task<IActionResult> CreateFromForm([FromForm] IndustryApiRequestModel? model) => CreateCoreAsync(model);

    /// <summary>POST /api/industry (application/json)</summary>
    [HttpPost]
    [Consumes("application/json")]
    public Task<IActionResult> CreateFromJson([FromBody] IndustryApiRequestModel? model) => CreateCoreAsync(model);

    /// <summary>PUT /api/industry/{id} (multipart/form-data with optional image upload)</summary>
    [HttpPut("{id:int}")]
    [Consumes("multipart/form-data")]
    public Task<IActionResult> UpdateFromForm(int id, [FromForm] IndustryApiRequestModel? model) => UpdateCoreAsync(id, model);

    /// <summary>PUT /api/industry/{id} (application/json)</summary>
    [HttpPut("{id:int}")]
    [Consumes("application/json")]
    public Task<IActionResult> UpdateFromJson(int id, [FromBody] IndustryApiRequestModel? model) => UpdateCoreAsync(id, model);

    /// <summary>DELETE /api/industry/{id}</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        try
        {
            if (!HasPermission("Delete"))
                return Forbid();

            var link = await FindEditableDemoLink(id);
            if (link == null)
                return NotFound(new { success = false, message = $"Industry demo link with ID {id} not found." });

            var imagePath = link.ImagePath;
            _db.IndustryDemoLinks.Remove(link);
            await _db.SaveChangesAsync();

            PortfolioImageHelper.DeleteImage(_env, imagePath);

            return Ok(new
            {
                success = true,
                message = "Industry demo link deleted successfully."
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "DELETE /api/industry/{Id} failed", id);
            return StatusCode(500, new { success = false, message = "Failed to delete industry demo link", error = ex.Message });
        }
    }

    private async Task<IActionResult> CreateCoreAsync(IndustryApiRequestModel? model)
    {
        try
        {
            if (!HasPermission("Create"))
                return Forbid();

            if (model == null || string.IsNullOrWhiteSpace(model.Category))
                return BadRequest(new { success = false, message = "Category is required." });

            if (string.IsNullOrWhiteSpace(model.DemoLink))
                return BadRequest(new { success = false, message = "Demo Link is required." });

            var resolvedCategory = await ResolveCategoryAsync(model.Category);
            if (resolvedCategory == null)
                return BadRequest(new { success = false, message = "Invalid category." });

            var file = PortfolioImageHelper.PickFile(model.Image, model.File, Request);
            var imageError = PortfolioImageHelper.ValidateImage(file);
            if (imageError != null)
                return BadRequest(new { success = false, message = imageError });

            string? imagePath = file != null
                ? await PortfolioImageHelper.SaveImageAsync(_env, "industries", file)
                : (string.IsNullOrWhiteSpace(model.ImagePath) ? null : model.ImagePath.Trim());

            var user = PermissionChecker.GetCurrentUser(_db, User);
            var demoLink = new IndustryDemoLink
            {
                AdminId = PermissionChecker.IsSuperAdmin(user) ? null : user?.GetEffectiveAdminId(),
                Category = resolvedCategory,
                DemoLink = model.DemoLink.Trim(),
                ImagePath = imagePath
            };

            _db.IndustryDemoLinks.Add(demoLink);
            await _db.SaveChangesAsync();

            return StatusCode(201, new
            {
                success = true,
                message = "Industry demo link created successfully.",
                data = ToDto(demoLink)
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "POST /api/industry failed");
            return StatusCode(500, new { success = false, message = "Failed to create industry demo link", error = ex.Message });
        }
    }

    private async Task<IActionResult> UpdateCoreAsync(int id, IndustryApiRequestModel? model)
    {
        try
        {
            if (!HasPermission("Edit"))
                return Forbid();

            var link = await FindEditableDemoLink(id);
            if (link == null)
                return NotFound(new { success = false, message = $"Industry demo link with ID {id} not found." });

            if (model == null)
                return BadRequest(new { success = false, message = "Invalid update payload." });

            if (!string.IsNullOrWhiteSpace(model.Category))
            {
                var resolvedCategory = await ResolveCategoryAsync(model.Category);
                if (resolvedCategory != null)
                    link.Category = resolvedCategory;
            }

            if (!string.IsNullOrWhiteSpace(model.DemoLink))
                link.DemoLink = model.DemoLink.Trim();

            var file = PortfolioImageHelper.PickFile(model.Image, model.File, Request);
            if (file != null)
            {
                var imageError = PortfolioImageHelper.ValidateImage(file);
                if (imageError != null)
                    return BadRequest(new { success = false, message = imageError });

                PortfolioImageHelper.DeleteImage(_env, link.ImagePath);
                link.ImagePath = await PortfolioImageHelper.SaveImageAsync(_env, "industries", file);
            }
            else if (!string.IsNullOrWhiteSpace(model.ImagePath))
            {
                link.ImagePath = model.ImagePath.Trim();
            }

            await _db.SaveChangesAsync();

            return Ok(new
            {
                success = true,
                message = "Industry demo link updated successfully.",
                data = ToDto(link)
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "PUT /api/industry/{Id} failed", id);
            return StatusCode(500, new { success = false, message = "Failed to update industry demo link", error = ex.Message });
        }
    }

    private bool HasPermission(string action) =>
        PermissionChecker.CanPerformAction(_db, User, "Industry", action);

    private IQueryable<IndustryDemoLink> IndustryDemoLinksForCurrentUser() =>
        ProductDataScope.IndustryLinks(_db, PermissionChecker.GetCurrentUser(_db, User));

    private async Task<IndustryDemoLink?> FindDemoLink(int id) =>
        await IndustryDemoLinksForCurrentUser().FirstOrDefaultAsync(item => item.Id == id);

    private async Task<IndustryDemoLink?> FindEditableDemoLink(int id) =>
        await ProductDataScope.EditableIndustryLinks(_db, PermissionChecker.GetCurrentUser(_db, User))
            .FirstOrDefaultAsync(item => item.Id == id);

    private async Task<string?> ResolveCategoryAsync(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var trimmed = input.Trim();
        var categories = await ProductLookupHelper.GetDynamicCategoriesAsync(
            _db,
            PermissionChecker.GetCurrentUser(_db, User));
        return categories.FirstOrDefault(c => string.Equals(c, trimmed, StringComparison.OrdinalIgnoreCase)) ?? trimmed;
    }

    private IndustryResponseDto ToDto(IndustryDemoLink l) => new()
    {
        Id = l.Id,
        AdminId = l.AdminId,
        Category = l.Category,
        DemoLink = l.DemoLink,
        ImagePath = l.ImagePath,
        ImageUrl = PortfolioImageHelper.ToImageUrl(Request, l.ImagePath)
    };
}

public class IndustryApiRequestModel
{
    public string Category { get; set; } = "";
    public string DemoLink { get; set; } = "";
    public string? ImagePath { get; set; }
    public IFormFile? Image { get; set; }
    public IFormFile? File { get; set; }
}

public class IndustryResponseDto
{
    public int Id { get; set; }
    public int? AdminId { get; set; }
    public string Category { get; set; } = "";
    public string DemoLink { get; set; } = "";
    public string? ImagePath { get; set; }
    public string? ImageUrl { get; set; }
}
