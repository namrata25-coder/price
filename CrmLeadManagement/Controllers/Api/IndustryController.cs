using CrmLeadManagement.Models;
using CrmLeadManagement.Security;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CrmLeadManagement.Controllers.Api;

/// <summary>
/// JSON REST API for Industry Demo Links.
/// Base route: /api/industry and /api/industries
/// Supports both Cookie and Bearer Token authentication.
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

    public IndustryApiController(AppDbContext db, ILogger<IndustryApiController> logger)
    {
        _db = db;
        _logger = logger;
    }

    /// <summary>
    /// GET /api/industry/categories
    /// Returns the list of standard supported industry categories.
    /// </summary>
    [HttpGet("categories")]
    public IActionResult GetCategories()
    {
        return Ok(new
        {
            success = true,
            data = IndustryCategories.All
        });
    }

    /// <summary>
    /// GET /api/industry?category=Food&search=demo
    /// Returns the list of industry demo links for the current tenant.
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

            return Ok(new
            {
                success = true,
                message = "Industry demo links retrieved.",
                totalCount = links.Count,
                categories = IndustryCategories.All,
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
    /// Returns a single industry demo link by ID.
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

    /// <summary>
    /// POST /api/industry
    /// Creates a new industry demo link for the current tenant.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] IndustryApiRequestModel model)
    {
        try
        {
            if (!HasPermission("Create"))
                return Forbid();

            if (model == null || string.IsNullOrWhiteSpace(model.Category))
                return BadRequest(new { success = false, message = "Category is required." });

            if (string.IsNullOrWhiteSpace(model.DemoLink))
                return BadRequest(new { success = false, message = "Demo Link is required." });

            var resolvedCategory = ResolveCategory(model.Category);
            if (resolvedCategory == null)
                return BadRequest(new { success = false, message = "Invalid category. Select from: " + string.Join(", ", IndustryCategories.All) });

            var user = PermissionChecker.GetCurrentUser(_db, User);
            var demoLink = new IndustryDemoLink
            {
                AdminId = PermissionChecker.IsSuperAdmin(user) ? null : user?.GetEffectiveAdminId(),
                Category = resolvedCategory,
                DemoLink = model.DemoLink.Trim()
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

    /// <summary>
    /// PUT /api/industry/{id}
    /// Updates an existing industry demo link.
    /// </summary>
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] IndustryApiRequestModel model)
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
                var resolvedCategory = ResolveCategory(model.Category);
                if (resolvedCategory != null)
                    link.Category = resolvedCategory;
            }

            if (!string.IsNullOrWhiteSpace(model.DemoLink))
                link.DemoLink = model.DemoLink.Trim();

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

    /// <summary>
    /// DELETE /api/industry/{id}
    /// Deletes an industry demo link.
    /// </summary>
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

            _db.IndustryDemoLinks.Remove(link);
            await _db.SaveChangesAsync();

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

    // ─── Helper Methods ───

    private bool HasPermission(string action) =>
        PermissionChecker.CanPerformAction(_db, User, "Product", action);

    private IQueryable<IndustryDemoLink> IndustryDemoLinksForCurrentUser() =>
        ProductDataScope.IndustryLinks(_db, PermissionChecker.GetCurrentUser(_db, User));

    private async Task<IndustryDemoLink?> FindDemoLink(int id) =>
        await IndustryDemoLinksForCurrentUser().FirstOrDefaultAsync(item => item.Id == id);

    private async Task<IndustryDemoLink?> FindEditableDemoLink(int id) =>
        await ProductDataScope.EditableIndustryLinks(_db, PermissionChecker.GetCurrentUser(_db, User))
            .FirstOrDefaultAsync(item => item.Id == id);

    private static string? ResolveCategory(string? input) =>
        IndustryCategories.All.FirstOrDefault(c => string.Equals(c, input?.Trim(), StringComparison.OrdinalIgnoreCase))
        ?? (string.IsNullOrWhiteSpace(input) ? null : input.Trim());

    private static IndustryResponseDto ToDto(IndustryDemoLink l) => new()
    {
        Id = l.Id,
        AdminId = l.AdminId,
        Category = l.Category,
        DemoLink = l.DemoLink
    };
}

public class IndustryApiRequestModel
{
    public string Category { get; set; } = "";
    public string DemoLink { get; set; } = "";
}

public class IndustryResponseDto
{
    public int Id { get; set; }
    public int? AdminId { get; set; }
    public string Category { get; set; } = "";
    public string DemoLink { get; set; } = "";
}
