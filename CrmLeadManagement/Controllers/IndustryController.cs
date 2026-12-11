using CrmLeadManagement.Models;
using CrmLeadManagement.Security;
using CrmLeadManagement.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CrmLeadManagement.Controllers;

/// <summary>
/// Industry Management page. The page itself is a single reusable screen; all
/// categories and products are loaded from /api/industry-catalog (database driven).
/// </summary>
[Authorize]
public class IndustryController : Controller
{
    private readonly AppDbContext _db;
    private readonly ILogger<IndustryController> _logger;

    public IndustryController(AppDbContext db, ILogger<IndustryController> logger)
    {
        _db = db;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index(int? category, int? product)
    {
        if (!HasPermission("View")) return AccessDenied();

        // Add the sample catalog once, so the first visit already shows categories.
        await IndustryCatalogService.EnsureSeededAsync(_db, PermissionChecker.GetCurrentUser(_db, User), _logger);

        ViewData["Title"] = "Industry Management";
        ViewData["ActivePage"] = "PortfolioIndustry";
        ViewData["CanCreateIndustry"] = HasPermission("Create");
        ViewData["CanEditIndustry"] = HasPermission("Edit");
        ViewData["CanDeleteIndustry"] = HasPermission("Delete");
        ViewData["InitialCategoryId"] = category;
        ViewData["InitialProductId"] = product;
        return View();
    }

    private bool HasPermission(string action) =>
        PermissionChecker.CanPerformAction(_db, User, "Industry", action);

    private IActionResult AccessDenied()
    {
        TempData["ErrorMessage"] = "Access Denied: You do not have permission to manage Industries.";
        return RedirectToAction("Index", "Home");
    }
}
