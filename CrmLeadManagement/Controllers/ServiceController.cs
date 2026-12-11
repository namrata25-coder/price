using CrmLeadManagement.Models;
using CrmLeadManagement.Security;
using CrmLeadManagement.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CrmLeadManagement.Controllers;

[Authorize]
public class ServiceController : Controller
{
    private readonly AppDbContext _db;
    private readonly ILogger<ServiceController> _logger;

    public ServiceController(AppDbContext db, ILogger<ServiceController> logger)
    {
        _db = db;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index(int? editId)
    {
        if (!HasPermission("View")) return AccessDenied();
        if (editId.HasValue && !HasPermission("Edit")) return AccessDenied();

        await EnsureDefaultOptionsAsync();

        var input = new PortfolioServiceInputModel();
        if (editId.HasValue)
        {
            var service = await EditableServicesForCurrentUser()
                .AsNoTracking()
                .FirstOrDefaultAsync(item => item.Id == editId.Value);
            if (service == null) return NotFound();

            input = new PortfolioServiceInputModel
            {
                ProjectName = service.ProjectName,
                Category = string.Equals(service.Category, "Other", StringComparison.OrdinalIgnoreCase) ? null : service.Category,
                Type = service.Type,
                Description = service.Description,
                Features = service.Features,
                Price = service.Price,
                DemoLink = service.DemoLink,
                TechStack = ServiceOptionCategories.Split(service.TechStack),
                Platforms = ServiceOptionCategories.Split(service.Platforms),
                PricingRange = service.PricingRange,
                DeliveryTime = service.DeliveryTime
            };
        }

        SetPageState();
        SetPermissions();
        return View(await BuildPageModelAsync(input, editId));
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id)
    {
        if (!HasPermission("View")) return AccessDenied();

        var service = await ServicesForCurrentUser()
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == id);
        if (service is null) return NotFound();

        await EnsureDefaultOptionsAsync();
        var input = new ServiceLeadInputModel
        {
            ServiceId = service.Id,
            ServiceType = service.Type,
            PricingRange = service.PricingRange,
            DeliveryTime = service.DeliveryTime
        };
        ViewBag.ServiceFields = ServiceLeadDetailsBuilder.BuildFormFields(
            service,
            await LoadOptionsAsync(),
            input);
        ViewBag.CanCreateServiceLead = CanCreateLead(CurrentUser());
        SetPageState();
        return View(service);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(PortfolioServicePageViewModel model)
    {
        if (!HasPermission("Create")) return AccessDenied();

        var options = await LoadOptionsAsync();
        RequirePlatform(model.Input);
        if (!ModelState.IsValid)
        {
            SetPageState();
            SetPermissions();
            model.EditingServiceId = null;
            model.Services = await LoadServicesAsync();
            model.Options = options;
            return View("Index", model);
        }

        var input = model.Input;
        var user = CurrentUser();
        var service = new PortfolioService
        {
            AdminId = PermissionChecker.IsSuperAdmin(user) ? null : user?.GetEffectiveAdminId(),
            ProjectName = input.ProjectName.Trim(),
            Category = string.IsNullOrWhiteSpace(input.Category) ? "Other" : input.Category.Trim(),
            Type = input.Type,
            Description = input.Description.Trim(),
            Features = input.Features.Trim(),
            Price = input.Price,
            DemoLink = string.IsNullOrWhiteSpace(input.DemoLink) ? null : NormalizeUrl(input.DemoLink)
        };
        ApplyOptionFields(service, input, options);
        _db.PortfolioServices.Add(service);

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
        {
            _db.Entry(service).State = EntityState.Detached;
            _logger.LogError(ex, "Failed to save portfolio service '{ProjectName}'", service.ProjectName);
            ModelState.AddModelError(string.Empty, "Service could not be saved. Please try again or contact support.");
            SetPageState();
            SetPermissions();
            model.EditingServiceId = null;
            model.Services = await LoadServicesAsync();
            model.Options = options;
            return View("Index", model);
        }

        TempData["SuccessMessage"] = "Service saved successfully.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Update(int id, PortfolioServicePageViewModel model)
    {
        if (!HasPermission("Edit")) return AccessDenied();

        var service = await EditableServicesForCurrentUser()
            .FirstOrDefaultAsync(item => item.Id == id);
        if (service == null) return NotFound();

        var options = await LoadOptionsAsync();
        RequirePlatform(model.Input);
        if (!ModelState.IsValid)
        {
            SetPageState();
            SetPermissions();
            model.EditingServiceId = id;
            model.Services = await LoadServicesAsync();
            model.Options = options;
            return View("Index", model);
        }

        var input = model.Input;
        service.ProjectName = input.ProjectName.Trim();
        service.Category = string.IsNullOrWhiteSpace(input.Category) ? "Other" : input.Category.Trim();
        service.Type = input.Type;
        service.Description = input.Description.Trim();
        service.Features = input.Features.Trim();
        service.Price = input.Price;
        service.DemoLink = string.IsNullOrWhiteSpace(input.DemoLink) ? null : NormalizeUrl(input.DemoLink);
        ApplyOptionFields(service, input, options);

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
        {
            _logger.LogError(ex, "Failed to update portfolio service {ServiceId}", id);
            ModelState.AddModelError(string.Empty, "Service changes could not be saved. Please try again or contact support.");
            SetPageState();
            SetPermissions();
            model.EditingServiceId = id;
            model.Services = await LoadServicesAsync();
            model.Options = options;
            return View("Index", model);
        }

        TempData["SuccessMessage"] = "Service updated successfully.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        if (!HasPermission("Delete")) return AccessDenied();

        var service = await EditableServicesForCurrentUser()
            .FirstOrDefaultAsync(item => item.Id == id);
        if (service == null) return NotFound();

        _db.PortfolioServices.Remove(service);
        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
        {
            _logger.LogError(ex, "Failed to delete portfolio service {ServiceId}", id);
            TempData["ErrorMessage"] = "Service could not be deleted. Please try again or contact support.";
            return RedirectToAction(nameof(Index));
        }

        TempData["SuccessMessage"] = "Service deleted successfully.";
        return RedirectToAction(nameof(Index));
    }

    // ── Dropdown options (Technology Stack, Platform, Pricing Range, Delivery Time) ──

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddOption(string category, string value)
    {
        if (!HasPermission("Create")) return AccessDenied();

        value = (value ?? "").Trim();
        if (!ServiceOptionCategories.IsValid(category))
        {
            TempData["ErrorMessage"] = "Unknown option type.";
            return RedirectToOptions();
        }
        if (value.Length == 0 || value.Length > 100)
        {
            TempData["ErrorMessage"] = "Option must be 1-100 characters.";
            return RedirectToOptions();
        }
        if (ServiceOptionCategories.IsMultiSelect(category) && value.Contains(','))
        {
            TempData["ErrorMessage"] = $"{ServiceOptionCategories.Label(category)} option cannot contain a comma.";
            return RedirectToOptions();
        }

        var exists = await ProductDataScope.ServiceOptions(_db, CurrentUser())
            .AnyAsync(o => o.Category == category && o.Value.ToLower() == value.ToLower());
        if (exists)
        {
            TempData["ErrorMessage"] = $"'{value}' already exists in {ServiceOptionCategories.Label(category)}.";
            return RedirectToOptions();
        }

        var user = CurrentUser();
        int? adminId = PermissionChecker.IsSuperAdmin(user) ? null : user?.GetEffectiveAdminId();
        var nextOrder = (await _db.ServiceOptions
            .Where(o => o.Category == category && o.AdminId == adminId)
            .MaxAsync(o => (int?)o.SortOrder) ?? 0) + 1;

        _db.ServiceOptions.Add(new ServiceOption
        {
            AdminId = adminId,
            Category = category,
            Value = value,
            SortOrder = nextOrder
        });

        try
        {
            await _db.SaveChangesAsync();
            TempData["SuccessMessage"] = $"'{value}' added to {ServiceOptionCategories.Label(category)}.";
        }
        catch (DbUpdateException ex)
        {
            _logger.LogError(ex, "Failed to add service option {Category}/{Value}", category, value);
            TempData["ErrorMessage"] = "Option could not be saved. Please try again.";
        }

        return RedirectToOptions();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteOption(int id)
    {
        if (!HasPermission("Delete")) return AccessDenied();

        var user = CurrentUser();
        var option = await ProductDataScope.ServiceOptions(_db, user).FirstOrDefaultAsync(o => o.Id == id);
        if (option == null) return NotFound();
        if (!ProductDataScope.CanModify(user, option.AdminId))
        {
            TempData["ErrorMessage"] = "Default options can only be removed by the Super Admin.";
            return RedirectToOptions();
        }

        _db.ServiceOptions.Remove(option);
        try
        {
            await _db.SaveChangesAsync();
            TempData["SuccessMessage"] = $"'{option.Value}' removed. Services that already use it keep their value.";
        }
        catch (DbUpdateException ex)
        {
            _logger.LogError(ex, "Failed to delete service option {OptionId}", id);
            TempData["ErrorMessage"] = "Option could not be deleted. Please try again.";
        }

        return RedirectToOptions();
    }

    // Checked here (not in the model) so the error shows together with the other field errors.
    private void RequirePlatform(PortfolioServiceInputModel input)
    {
        if (input.Platforms == null || !input.Platforms.Any(p => !string.IsNullOrWhiteSpace(p)))
        {
            ModelState.AddModelError("Input.Platforms", "Select at least one platform.");
        }
    }

    private IActionResult RedirectToOptions() =>
        Redirect((Url.Action(nameof(Index)) ?? "/Service") + "#service-options");

    /// <summary>Creates the default global options once, the first time the page is opened.</summary>
    private async Task EnsureDefaultOptionsAsync()
    {
        if (await _db.ServiceOptions.AnyAsync(o => o.AdminId == null)) return;

        foreach (var (category, values) in ServiceOptionCategories.Defaults)
        {
            for (var i = 0; i < values.Length; i++)
            {
                _db.ServiceOptions.Add(new ServiceOption
                {
                    AdminId = null,
                    Category = category,
                    Value = values[i],
                    SortOrder = i + 1
                });
            }
        }

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
        {
            _logger.LogWarning(ex, "Could not seed default service options");
            _db.ChangeTracker.Clear();
        }
    }

    private async Task<Dictionary<string, List<ServiceOption>>> LoadOptionsAsync()
    {
        var all = await ProductDataScope.ServiceOptions(_db, CurrentUser())
            .AsNoTracking()
            .ToListAsync();

        return ServiceOptionCategories.All.ToDictionary(
            category => category,
            category => all
                .Where(o => o.Category == category)
                .OrderBy(o => o.AdminId.HasValue ? 1 : 0)   // defaults first, then company's own
                .ThenBy(o => o.SortOrder)
                .ThenBy(o => o.Value)
                .ToList());
    }

    /// <summary>
    /// Saves the 4 dropdown fields. Only values that exist in the options list are kept,
    /// plus values the service already had (so deleting an option never wipes old data).
    /// </summary>
    private static void ApplyOptionFields(PortfolioService service, PortfolioServiceInputModel input,
        Dictionary<string, List<ServiceOption>> options)
    {
        service.TechStack = JoinAllowed(input.TechStack, options, ServiceOptionCategories.TechStack, service.TechStack, 1000);
        service.Platforms = JoinAllowed(input.Platforms, options, ServiceOptionCategories.Platform, service.Platforms, 500);
        service.PricingRange = PickAllowed(input.PricingRange, options, ServiceOptionCategories.PricingRange, service.PricingRange);
        service.DeliveryTime = PickAllowed(input.DeliveryTime, options, ServiceOptionCategories.DeliveryTime, service.DeliveryTime);
    }

    private static HashSet<string> AllowedValues(Dictionary<string, List<ServiceOption>> options, string category, string? existing)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (options.TryGetValue(category, out var list))
        {
            foreach (var o in list) set.Add(o.Value);
        }

        if (ServiceOptionCategories.IsMultiSelect(category))
        {
            foreach (var v in ServiceOptionCategories.Split(existing)) set.Add(v);
        }
        else if (!string.IsNullOrWhiteSpace(existing))
        {
            set.Add(existing.Trim());
        }
        return set;
    }

    private static string? JoinAllowed(IEnumerable<string>? selected, Dictionary<string, List<ServiceOption>> options,
        string category, string? existing, int maxLength)
    {
        var allowed = AllowedValues(options, category, existing);
        var kept = (selected ?? Enumerable.Empty<string>())
            .Select(v => v?.Trim() ?? "")
            .Where(v => v.Length > 0 && allowed.Contains(v))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (kept.Count == 0) return null;

        var joined = string.Join(", ", kept);
        return joined.Length > maxLength ? joined[..maxLength] : joined;
    }

    private static string? PickAllowed(string? selected, Dictionary<string, List<ServiceOption>> options,
        string category, string? existing)
    {
        var value = selected?.Trim();
        if (string.IsNullOrEmpty(value)) return null;
        var allowed = AllowedValues(options, category, existing);
        return allowed.Contains(value) ? value : null;
    }

    private UserRoleEntry? CurrentUser() => PermissionChecker.GetCurrentUser(_db, User);

    private bool HasPermission(string action) =>
        PermissionChecker.CanPerformAction(_db, User, "Service", action);

    // Read scope: own company + global Super Admin services.
    private IQueryable<PortfolioService> ServicesForCurrentUser() =>
        ProductDataScope.Services(_db, CurrentUser());

    // Write scope: own company only (Super Admin: all).
    private IQueryable<PortfolioService> EditableServicesForCurrentUser() =>
        ProductDataScope.EditableServices(_db, CurrentUser());

    private async Task<PortfolioServicePageViewModel> BuildPageModelAsync(PortfolioServiceInputModel input, int? editingServiceId)
    {
        var services = await LoadServicesAsync();
        return new PortfolioServicePageViewModel
        {
            Input = input,
            Services = services,
            EditingServiceId = editingServiceId,
            Options = await LoadOptionsAsync()
        };
    }

    private Task<List<PortfolioService>> LoadServicesAsync() =>
        ServicesForCurrentUser()
            .AsNoTracking()
            .OrderByDescending(service => service.Id)
            .ToListAsync();

    private void SetPermissions()
    {
        ViewData["CanCreateService"] = HasPermission("Create");
        ViewData["CanEditService"] = HasPermission("Edit");
        ViewData["CanDeleteService"] = HasPermission("Delete");
        ViewData["CurrentUserEntry"] = CurrentUser();
    }

    private bool CanCreateLead(UserRoleEntry? user) =>
        PermissionChecker.IsAdmin(User, user) ||
        PermissionChecker.IsSuperAdmin(User, user) ||
        PermissionChecker.HasModulePermission(_db, user, "Lead List", "Create") ||
        PermissionChecker.HasModulePermission(_db, user, "Assigned Leads", "Create");

    private IActionResult AccessDenied()
    {
        TempData["ErrorMessage"] = "Access Denied: You do not have permission to manage Services.";
        return RedirectToAction("Index", "Home");
    }

    private void SetPageState()
    {
        ViewData["Title"] = "Service Management";
        ViewData["ActivePage"] = "PortfolioService";
        // Category dropdown = the company's Industry categories (Portfolio → Industry)
        ViewData["IndustryCategories"] = IndustryCatalogService.Categories(_db, CurrentUser())
            .AsNoTracking()
            .Where(c => c.IsActive && c.Name != "")
            .OrderBy(c => c.SortOrder).ThenBy(c => c.Name)
            .Select(c => c.Name)
            .ToList();
    }

    private static string NormalizeUrl(string url) =>
        url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
        url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            ? url.Trim()
            : $"https://{url.Trim()}";
}
