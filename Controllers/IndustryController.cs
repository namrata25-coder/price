using CrmLeadManagement.Models;
using CrmLeadManagement.Security;
using CrmLeadManagement.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CrmLeadManagement.Controllers;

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
    public async Task<IActionResult> Index(string? category)
    {
        if (!HasPermission("View")) return AccessDenied();

        var categories = await GetIndustryCategoriesAsync();
        var selectedCategory = ResolveCategory(category, categories);
        if (!string.IsNullOrWhiteSpace(category) && selectedCategory == null)
            return BadRequest();

        SetPageState();
        return View(await BuildPageModelAsync(new IndustryDemoInputModel
        {
            Category = selectedCategory ?? ""
        }, selectedCategory, categories));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(IndustryDemoInputModel input)
    {
        if (!HasPermission("Create")) return AccessDenied();

        var categories = await GetIndustryCategoriesAsync();
        var selectedCategory = ResolveCategory(input.Category, categories);
        if (!string.IsNullOrWhiteSpace(input.Category) && selectedCategory == null)
            ModelState.AddModelError(nameof(input.Category), "Select a valid category.");

        if (!ModelState.IsValid)
        {
            SetPageState();
            return View("Index", await BuildPageModelAsync(input, selectedCategory, categories));
        }

        var user = PermissionChecker.GetCurrentUser(_db, User);
        var demoLink = new IndustryDemoLink
        {
            AdminId = PermissionChecker.IsSuperAdmin(user) ? null : user?.GetEffectiveAdminId(),
            Category = selectedCategory!,
            DemoLink = input.DemoLink.Trim()
        };
        _db.IndustryDemoLinks.Add(demoLink);

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
        {
            _db.Entry(demoLink).State = EntityState.Detached;
            _logger.LogError(ex, "Failed to save industry demo link for category {Category}", demoLink.Category);
            ModelState.AddModelError(string.Empty, "Demo link could not be saved. Please try again or contact support.");
            SetPageState();
            return View("Index", await BuildPageModelAsync(input, demoLink.Category, categories));
        }

        TempData["SuccessMessage"] = "Industry demo link saved successfully.";
        return RedirectToAction(nameof(Index), new { category = demoLink.Category });
    }

    private async Task<IndustryPageViewModel> BuildPageModelAsync(
        IndustryDemoInputModel input,
        string? selectedCategory,
        IReadOnlyList<string> categories)
    {
        var user = PermissionChecker.GetCurrentUser(_db, User);
        var demoLinks = selectedCategory == null
            ? new List<IndustryDemoLink>()
            : await IndustryLinksForCurrentUser()
                .AsNoTracking()
                .Where(link => link.Category == selectedCategory)
                .OrderByDescending(link => link.Id)
                .ToListAsync();
        var products = selectedCategory == null
            ? new List<Product>()
            : await ProductDataScope.Products(_db, user)
                .AsNoTracking()
                .Where(product => product.Category == selectedCategory)
                .OrderByDescending(product => product.Id)
                .ToListAsync();
        var services = selectedCategory == null
            ? new List<PortfolioService>()
            : await ProductDataScope.Services(_db, user)
                .AsNoTracking()
                .Where(service => service.Category == selectedCategory)
                .OrderByDescending(service => service.Id)
                .ToListAsync();

        return new IndustryPageViewModel
        {
            Input = input,
            Categories = categories,
            SelectedCategory = selectedCategory,
            DemoLinks = demoLinks,
            Products = products,
            Services = services
        };
    }

    // Read scope: own company + global Super Admin demo links.
    private IQueryable<IndustryDemoLink> IndustryLinksForCurrentUser() =>
        ProductDataScope.IndustryLinks(_db, PermissionChecker.GetCurrentUser(_db, User));

    private bool HasPermission(string action) =>
        PermissionChecker.CanPerformAction(_db, User, "Product", action);

    private IActionResult AccessDenied()
    {
        TempData["ErrorMessage"] = "Access Denied: You do not have permission to manage Industries.";
        return RedirectToAction("Index", "Home");
    }

    private void SetPageState()
    {
        ViewData["Title"] = "Industry Management";
        ViewData["ActivePage"] = "PortfolioIndustry";
        ViewData["CanCreateIndustry"] = HasPermission("Create");
    }

    private async Task<IReadOnlyList<string>> GetIndustryCategoriesAsync()
    {
        var productCategories = await ProductLookupHelper.GetDynamicCategoriesAsync(
            _db,
            PermissionChecker.GetCurrentUser(_db, User));
        return IndustryCategories.All
            .Concat(productCategories)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(category => category, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string? ResolveCategory(string? category, IReadOnlyList<string> categories) =>
        string.IsNullOrWhiteSpace(category)
            ? null
            : categories.FirstOrDefault(value =>
                string.Equals(value, category.Trim(), StringComparison.OrdinalIgnoreCase));
}
