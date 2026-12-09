using System.Text.Json.Serialization;
using CrmLeadManagement.Models;
using CrmLeadManagement.Models.Dtos.App;
using CrmLeadManagement.Security;
using CrmLeadManagement.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CrmLeadManagement.Controllers.AppApi;

/// <summary>
/// MOBILE/APP API for Company Category -> Sub-Category (used by the Add Lead form in the app).
/// Base route: /api/v1/app/company-subcategories
/// Auth: "Authorization: Bearer {token}" from /api/v1/app/auth/login.
///
///   GET  /api/v1/app/company-subcategories                       all categories with their sub-categories
///   GET  /api/v1/app/company-subcategories?category=Restaurant   sub-categories of one category
///   POST /api/v1/app/company-subcategories                       add a sub-category manually
///        body: { "categoryName": "Restaurant", "subCategoryName": "Cafe" }
///
/// Data comes only from the database: categories = active Industry catalog categories of the
/// company, sub-categories = rows in CompanySubCategoryOptions. Nothing is hard-coded.
/// </summary>
[ApiController]
[Route("api/v1/app/company-subcategories")]
[Produces("application/json")]
[Authorize(AuthenticationSchemes = CookieAuthenticationDefaults.AuthenticationScheme + "," + BearerTokenAuthenticationHandler.SchemeName)]
public class AppCompanySubCategoriesController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ILogger<AppCompanySubCategoriesController> _logger;

    public AppCompanySubCategoriesController(AppDbContext db, ILogger<AppCompanySubCategoriesController> logger)
    {
        _db = db;
        _logger = logger;
    }

    public sealed record AppCompanySubCategoryGroupDto(
        [property: JsonPropertyName("category")] string Category,
        [property: JsonPropertyName("subCategories")] List<string> SubCategories);

    public sealed record AppAddCompanySubCategoryRequest(string? CategoryName, string? SubCategoryName);

    public sealed record AppAddCompanySubCategoryResultDto(
        [property: JsonPropertyName("categoryName")] string CategoryName,
        [property: JsonPropertyName("subCategoryName")] string SubCategoryName,
        [property: JsonPropertyName("subCategories")] List<string> SubCategories);

    /// <summary>
    /// GET /api/v1/app/company-subcategories
    /// GET /api/v1/app/company-subcategories?category=Restaurant
    /// </summary>
    [HttpGet]
    public IActionResult Get([FromQuery] string? category)
    {
        try
        {
            var currentUser = PermissionChecker.GetCurrentUser(_db, User);
            var map = CompanyCategoryService.GetMap(_db, User, currentUser);

            if (!string.IsNullOrWhiteSpace(category))
            {
                var key = map.Keys.FirstOrDefault(k => string.Equals(k, category.Trim(), StringComparison.OrdinalIgnoreCase));
                if (key is null)
                    return NotFound(AppApiErrorResponse.Fail($"Company category '{category.Trim()}' not found."));

                return Ok(AppApiResponse<AppCompanySubCategoryGroupDto>.Ok(
                    new AppCompanySubCategoryGroupDto(key, map[key]),
                    "Sub-categories retrieved successfully."));
            }

            var groups = map.Select(kv => new AppCompanySubCategoryGroupDto(kv.Key, kv.Value)).ToList();
            return Ok(AppApiResponse<List<AppCompanySubCategoryGroupDto>>.Ok(
                groups,
                "Company categories retrieved successfully."));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load company sub-categories.");
            return StatusCode(StatusCodes.Status500InternalServerError,
                AppApiErrorResponse.Fail("An error occurred while retrieving company sub-categories."));
        }
    }

    /// <summary>
    /// POST /api/v1/app/company-subcategories
    /// body: { "categoryName": "Restaurant", "subCategoryName": "Cafe" }
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> Add([FromBody] AppAddCompanySubCategoryRequest? request)
    {
        try
        {
            var currentUser = PermissionChecker.GetCurrentUser(_db, User);
            var (error, subName, subs) = await CompanyCategoryService.AddSubCategoryAsync(
                _db, User, currentUser, request?.CategoryName, request?.SubCategoryName);

            if (error is not null)
                return BadRequest(AppApiErrorResponse.Fail(error));

            var map = CompanyCategoryService.GetMap(_db, User, currentUser);
            var categoryName = map.Keys.FirstOrDefault(k =>
                string.Equals(k, (request?.CategoryName ?? "").Trim(), StringComparison.OrdinalIgnoreCase))
                ?? (request?.CategoryName ?? "").Trim();

            return Ok(AppApiResponse<AppAddCompanySubCategoryResultDto>.Ok(
                new AppAddCompanySubCategoryResultDto(categoryName, subName, subs),
                "Sub-category saved successfully."));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to add company sub-category.");
            return StatusCode(StatusCodes.Status500InternalServerError,
                AppApiErrorResponse.Fail("An error occurred while saving the sub-category."));
        }
    }
}
