using System.Security.Claims;
using CrmLeadManagement.Models;
using CrmLeadManagement.Models.Dtos;
using CrmLeadManagement.Security;
using CrmLeadManagement.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CrmLeadManagement.Controllers;

[Authorize]
public class LeadController : Controller
{
    private readonly AppDbContext _db;
    private readonly ISaaSPaymentService _paymentService;
    private readonly IFileStorage _fileStorage;

    public LeadController(AppDbContext db, ISaaSPaymentService paymentService, IFileStorage fileStorage)
    {
        _db = db;
        _paymentService = paymentService;
        _fileStorage = fileStorage;
    }

    // GET /Lead/Stats - Web endpoint returning LeadStatsResponseDto with tenant & role scoping
    [HttpGet]
    public async Task<IActionResult> Stats([FromQuery] LeadStatsRequest? filter)
    {
        var stats = await LeadStatsHelper.BuildStatsAsync(_db, User, filter);
        return Json(stats);
    }

    // GET /Lead/List
    public IActionResult List(int? adminId = null)
    {
        var authEmail = User.FindFirst(ClaimTypes.Email)?.Value;
        var currentUser = _db.Users.FirstOrDefault(u => u.Email == authEmail);
        bool isSuperAdmin = PermissionChecker.IsSuperAdmin(User, currentUser);
        bool isAdmin = User.IsInRole("Admin") || (currentUser != null && string.Equals(currentUser.Role, "Admin", StringComparison.OrdinalIgnoreCase)) || isSuperAdmin;

        if (!isAdmin && !PermissionChecker.HasModulePermission(_db, currentUser, "Lead List", "View"))
        {
            if (PermissionChecker.HasModulePermission(_db, currentUser, "Assigned Leads", "View"))
            {
                return RedirectToAction(nameof(Assigned));
            }
            TempData["ErrorMessage"] = "Access Denied: You do not have permission to view the Lead List.";
            return RedirectToAction("Projects", "Work");
        }

        var effectiveAdminFilter = isSuperAdmin ? adminId : null;
        ViewData["Title"] = "Lead List";
        ViewData["ActivePage"] = "LeadList";
        ViewBag.SelectedAdminId = effectiveAdminFilter;
        var categoryMap = GetCompanyCategoryMap(currentUser);
        ViewBag.CompanyCategoryMap = categoryMap;
        ViewBag.CompanyCategories = categoryMap.Keys.ToList();
        ViewBag.CompanyEmployees = GetCompanyEmployees(currentUser);
        ViewBag.CurrentUserName = currentUser?.Name ?? User.FindFirst(ClaimTypes.Name)?.Value ?? User.Identity?.Name ?? "";
        ViewBag.IsLeadAdmin = PermissionChecker.IsAdmin(User, currentUser);

        var leads = LeadDataScope.VisibleLeads(_db, User, effectiveAdminFilter).ToList();
        ViewBag.TotalLeadCount = leads.Count;
        ViewBag.ProductLeads = leads
            .Where(lead => lead.ProductId.HasValue)
            .Select(lead => new ProductLeadListItem(
                lead,
                ProductLeadDetailsBuilder.GetSnapshotValue(lead.ProductDetailsJson, nameof(Product.Name)),
                ProductLeadDetailsBuilder.GetSnapshotValue(lead.ProductDetailsJson, nameof(Product.Category)),
                ProductLeadDetailsBuilder.GetSnapshotValue(lead.ProductDetailsJson, nameof(Product.ServiceType)),
                ProductLeadDetailsBuilder.GetLeadTotalPrice(lead.ProductDetailsJson)))
            .ToList();
        ViewBag.ServiceLeads = leads
            .Where(lead => lead.ServiceId.HasValue)
            .Select(lead => new ServiceLeadListItem(
                lead,
                ServiceLeadDetailsBuilder.GetSnapshotValue(lead.ServiceDetailsJson, nameof(PortfolioService.ProjectName)),
                ServiceLeadDetailsBuilder.GetSnapshotValue(lead.ServiceDetailsJson, nameof(PortfolioService.Category)),
                ServiceLeadDetailsBuilder.GetSnapshotValue(lead.ServiceDetailsJson, nameof(PortfolioService.Type)),
                ServiceLeadDetailsBuilder.GetLeadTotalPrice(lead.ServiceDetailsJson)))
            .ToList();

        return View(leads.Where(lead => !lead.ProductId.HasValue && !lead.ServiceId.HasValue).ToList());
    }

    // GET /Lead/Assigned
    public IActionResult Assigned()
    {
        var authEmail = User.FindFirst(ClaimTypes.Email)?.Value;
        var currentUser = _db.Users.FirstOrDefault(u => u.Email == authEmail);
        bool isAdmin = User.IsInRole("Admin") || (currentUser != null && string.Equals(currentUser.Role, "Admin", StringComparison.OrdinalIgnoreCase));

        if (!isAdmin && !PermissionChecker.HasModulePermission(_db, currentUser, "Assigned Leads", "View"))
        {
            if (PermissionChecker.HasModulePermission(_db, currentUser, "Lead List", "View"))
            {
                return RedirectToAction(nameof(List));
            }
            TempData["ErrorMessage"] = "Access Denied: You do not have permission to view Assigned Leads.";
            return RedirectToAction("Projects", "Work");
        }

        ViewData["Title"] = "Assigned Leads";
        ViewData["ActivePage"] = "AssignedList";
        var categoryMap = GetCompanyCategoryMap(currentUser);
        ViewBag.CompanyCategoryMap = categoryMap;
        ViewBag.CompanyCategories = categoryMap.Keys.ToList();
        ViewBag.CompanyEmployees = GetCompanyEmployees(currentUser);
        ViewBag.CurrentUserName = currentUser?.Name ?? User.FindFirst(ClaimTypes.Name)?.Value ?? User.Identity?.Name ?? "";
        ViewBag.IsLeadAdmin = PermissionChecker.IsAdmin(User, currentUser);

        var scoped = LeadDataScope.VisibleLeads(_db, User)
            .Where(l => !string.IsNullOrWhiteSpace(l.AssignedTo))
            .ToList();
        return View(scoped);
    }

    private List<string> GetCompanyEmployees(UserRoleEntry? currentUser)
    {
        var effectiveAdminId = currentUser?.GetEffectiveAdminId();
        var usersQuery = _db.Users.AsNoTracking()
            .Where(u => !string.IsNullOrWhiteSpace(u.Name) && u.Status == "Active");

        if (effectiveAdminId.HasValue)
        {
            usersQuery = usersQuery.Where(u => u.Id == effectiveAdminId.Value || u.AdminId == effectiveAdminId.Value);
        }

        var names = usersQuery
            .OrderBy(u => u.Name)
            .Select(u => u.Name.Trim())
            .Distinct()
            .ToList();

        if (names.Count == 0)
            names = LookupData.Employees.ToList();

        var currentName = (currentUser?.Name ?? User.FindFirst(ClaimTypes.Name)?.Value ?? User.Identity?.Name ?? "").Trim();
        if (!string.IsNullOrWhiteSpace(currentName) &&
            !names.Contains(currentName, StringComparer.OrdinalIgnoreCase))
        {
            names.Insert(0, currentName);
        }

        return names;
    }

    private Dictionary<string, List<string>> GetCompanyCategoryMap(UserRoleEntry? currentUser) =>
        CompanyCategoryService.GetMap(_db, User, currentUser);

    [HttpGet]
    public IActionResult CompanySubCategories(string? category)
    {
        var authEmail = User.FindFirst(ClaimTypes.Email)?.Value;
        var currentUser = _db.Users.FirstOrDefault(u => u.Email == authEmail);
        return Json(CompanyCategoryService.GetSubCategories(_db, User, currentUser, category));
    }

    public record AddCompanySubCategoryRequest(string? CategoryName, string? SubCategoryName);

    [HttpPost]
    public async Task<IActionResult> AddCompanySubCategory([FromBody] AddCompanySubCategoryRequest request)
    {
        var authEmail = User.FindFirst(ClaimTypes.Email)?.Value;
        var currentUser = _db.Users.FirstOrDefault(u => u.Email == authEmail);
        var (error, subName, subs) = await CompanyCategoryService.AddSubCategoryAsync(
            _db, User, currentUser, request?.CategoryName, request?.SubCategoryName);
        if (error is not null)
            return BadRequest(new { success = false, message = error });

        return Json(new
        {
            success = true,
            categoryName = (request?.CategoryName ?? "").Trim(),
            subCategoryName = subName,
            subCategories = subs
        });
    }

    // GET /Lead/Details?id=LD-1001&tab=call
    // subtab is only relevant when tab=finance (estimation | quotation | proposal)
    public IActionResult Details(string id, string? tab, string? subtab)
    {
        var authEmail = User.FindFirst(ClaimTypes.Email)?.Value;
        var currentUser = _db.Users.FirstOrDefault(u => u.Email == authEmail);
        bool isAdmin = User.IsInRole("Admin") || (currentUser != null && string.Equals(currentUser.Role, "Admin", StringComparison.OrdinalIgnoreCase));

        if (!isAdmin && !PermissionChecker.HasModulePermission(_db, currentUser, "Lead List", "View") &&
            !PermissionChecker.HasModulePermission(_db, currentUser, "Assigned Leads", "View"))
        {
            TempData["ErrorMessage"] = "Access Denied: You do not have permission to view lead details.";
            return RedirectToAction(nameof(Assigned));
        }

        var lead = LeadDataScope.GetVisibleLead(_db, User, id);
        if (lead is null)
        {
            TempData["ErrorMessage"] = "Lead not found or you do not have access to view it.";
            return RedirectToAction(isAdmin ? nameof(List) : nameof(Assigned));
        }

        ViewData["Title"] = "Lead Details";
        ViewData["ActivePage"] = "LeadList";
        ViewData["ActiveTab"] = string.IsNullOrWhiteSpace(tab) ? "call" : tab;
        ViewData["ActiveFinanceSubTab"] = string.IsNullOrWhiteSpace(subtab) ? "estimation" : subtab;
        ViewBag.ProductFields = lead.ProductId.HasValue
            ? ProductLeadDetailsBuilder.ReadSnapshotFields(lead.ProductDetailsJson)
            : Array.Empty<ProductLeadDetailField>();
        ViewBag.ServiceFields = lead.ServiceId.HasValue
            ? ServiceLeadDetailsBuilder.ReadSnapshotFields(lead.ServiceDetailsJson)
            : Array.Empty<ServiceLeadDetailField>();
        return View(lead);
    }

    [HttpGet]
    public async Task<IActionResult> PurchaseItems(string? purchaseType)
    {
        var currentUser = CurrentUser();
        if (!PermissionChecker.IsAdmin(User, currentUser) &&
            !PermissionChecker.IsSuperAdmin(User, currentUser) &&
            !PermissionChecker.HasModulePermission(_db, currentUser, "Lead List", "View") &&
            !PermissionChecker.HasModulePermission(_db, currentUser, "Assigned Leads", "View"))
        {
            return Forbid();
        }

        var kind = NormalizePurchaseType(purchaseType);
        if (kind is null)
        {
            return BadRequest(new { message = "Select a valid purchase type." });
        }

        var records = await IndustryCatalogService.Products(_db, currentUser)
            .AsNoTracking()
            .Where(item => item.Kind == kind && item.Status == "Active")
            .OrderBy(item => item.Name)
            .Select(item => new
            {
                item.Id,
                item.Name,
                CategoryName = item.IndustryCategory!.Name,
                item.ProductType,
                item.ProjectType,
                item.ShortDescription,
                item.FullDescription,
                item.Features,
                item.Modules,
                item.Platforms,
                item.Technologies,
                item.DevelopmentPrice,
                item.MonthlyMaintenancePrice,
                item.HourlyRate,
                item.DeliveryTime,
                item.TaxId
            })
            .ToListAsync();

        var availableTaxes = await ProductLookupHelper.GetDynamicProductTaxesAsync(_db, currentUser);
        var items = records.Select(item =>
        {
            var tax = availableTaxes.FirstOrDefault(option => option.Id == item.TaxId);
            return new
            {
                item.Id,
                item.Name,
                Category = kind == IndustryItemKinds.CustomSoftware ? item.ProductType : item.CategoryName,
                ProjectType = kind == IndustryItemKinds.CustomSoftware ? item.ProjectType : null,
                Description = item.FullDescription ?? item.ShortDescription,
                Features = JoinPurchaseFeatures(item.Features, item.Modules),
                item.Platforms,
                item.Technologies,
                Price = item.DevelopmentPrice ?? item.HourlyRate ?? item.MonthlyMaintenancePrice,
                TaxRate = tax?.TaxRate ?? 0m,
                TaxName = tax?.TaxName ?? "No Tax",
                item.DeliveryTime
            };
        });
        var durations = kind == IndustryItemKinds.Service
            ? records.Select(item => item.DeliveryTime)
                .Where(duration => !string.IsNullOrWhiteSpace(duration))
                .Select(duration => duration!.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(duration => duration, StringComparer.OrdinalIgnoreCase)
                .ToList()
            : new List<string>();

        return Json(new { items, durations });
    }

    [HttpGet]
    public async Task<IActionResult> ProductCreate(int productId)
    {
        var currentUser = CurrentUser();
        if (!CanCreateLead(currentUser))
        {
            TempData["ErrorMessage"] = "Access Denied: You do not have permission to create leads.";
            return RedirectToAction(nameof(List));
        }

        var product = await FindVisibleProductAsync(productId, currentUser);
        if (product is null)
        {
            TempData["ErrorMessage"] = "Product not found or you do not have access to it.";
            return RedirectToAction("Index", "Product");
        }

        var input = new ProductLeadInputModel
        {
            ProductId = product.Id,
            ProductCategory = product.Category,
            ProductServiceType = product.ServiceType,
            Source = LookupData.Sources.FirstOrDefault() ?? "",
            LeadStatus = LookupData.Statuses.FirstOrDefault() ?? "",
            AssignedTo = LookupData.Employees.FirstOrDefault() ?? ""
        };
        var defaultPricing = ProductLeadDetailsBuilder.GetDefaultPricingSelection(product);
        if (defaultPricing.HasValue)
        {
            input.ProductPlanIndex = defaultPricing.Value.PlanIndex;
            input.ProductPricingIndex = defaultPricing.Value.PricingIndex;
        }

        return View(await BuildProductLeadFormAsync(product, input, currentUser));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ProductCreate([Bind(Prefix = "Input")] ProductLeadInputModel input, IFormFile? leadImage = null)
    {
        var currentUser = CurrentUser();
        if (!CanCreateLead(currentUser))
        {
            TempData["ErrorMessage"] = "Access Denied: You do not have permission to create leads.";
            return RedirectToAction(nameof(List));
        }

        var product = await FindVisibleProductAsync(input.ProductId, currentUser);
        if (product is null)
        {
            TempData["ErrorMessage"] = "Product not found or you do not have access to it.";
            return RedirectToAction("Index", "Product");
        }

        input.ProductCategory ??= product.Category;
        input.ProductServiceType ??= product.ServiceType;
        var categories = await ProductLookupHelper.GetDynamicCategoriesAsync(_db, currentUser);
        var serviceTypes = await ProductLookupHelper.GetDynamicServiceTypesAsync(_db, currentUser);

        if (string.IsNullOrWhiteSpace(input.LeadName))
            ModelState.AddModelError("Input." + nameof(input.LeadName), "Lead name is required.");
        if (string.IsNullOrWhiteSpace(input.CompanyName))
            ModelState.AddModelError("Input." + nameof(input.CompanyName), "Company name is required.");
        if (string.IsNullOrWhiteSpace(input.MobileNumber))
            ModelState.AddModelError("Input." + nameof(input.MobileNumber), "Mobile number is required.");
        if (string.IsNullOrWhiteSpace(input.Email))
            ModelState.AddModelError("Input." + nameof(input.Email), "Email is required.");
        if (!ProductLeadDetailsBuilder.IsOptionAllowed(input.ProductCategory, product.Category, categories))
            ModelState.AddModelError("Input." + nameof(input.ProductCategory), "Select a valid product category.");
        if (!ProductLeadDetailsBuilder.IsOptionAllowed(
                input.ProductServiceType,
                product.ServiceType,
                serviceTypes,
                allowEmpty: true))
        {
            ModelState.AddModelError("Input." + nameof(input.ProductServiceType), "Select a valid product service type.");
        }
        if (!ProductLeadDetailsBuilder.TryGetPricingSelection(
                product,
                input.ProductPlanIndex,
                input.ProductPricingIndex,
                out _,
                out _))
        {
            ModelState.AddModelError("Input." + nameof(input.ProductPlanIndex), "Select a valid product plan and duration.");
        }

        var productLeadLimitError = await LeadLimitErrorAsync(currentUser?.GetEffectiveAdminId());
        if (productLeadLimitError != null)
            ModelState.AddModelError(string.Empty, productLeadLimitError);

        var leadImageError = ValidateLeadImageFile(leadImage);
        if (leadImageError != null)
            ModelState.AddModelError(string.Empty, leadImageError);

        if (!ModelState.IsValid)
            return View(await BuildProductLeadFormAsync(product, input, currentUser));

        var effectiveAdminId = currentUser?.GetEffectiveAdminId();

        var lead = input.ToLead();
        lead.Location = string.Join(", ", new[] { input.Address, input.City, input.State, input.Country }
            .Where(value => !string.IsNullOrWhiteSpace(value)));
        lead.ProductId = product.Id;
        lead.ProductDetailsJson = ProductLeadDetailsBuilder.CreateSnapshot(
            product,
            input.ProductPlanIndex,
            input.ProductPricingIndex,
            input.ProductCategory,
            input.ProductServiceType);
        lead.AdminId = effectiveAdminId;
        lead.AdminCode = currentUser?.AdminCode;
        lead = LeadStore.AddLead(lead);
        await ApplyLeadImageChangeAsync(lead, leadImage, removeLeadImage: false, currentUser);

        TempData["SuccessMessage"] = "Product lead created successfully.";
        return RedirectToAction(nameof(Details), new { id = lead.LeadId });
    }

    [HttpGet]
    public async Task<IActionResult> ServiceCreate(int serviceId)
    {
        var currentUser = CurrentUser();
        if (!CanCreateLead(currentUser))
        {
            TempData["ErrorMessage"] = "Access Denied: You do not have permission to create leads.";
            return RedirectToAction(nameof(List));
        }

        var service = await FindVisibleServiceAsync(serviceId, currentUser);
        if (service is null)
        {
            TempData["ErrorMessage"] = "Service not found or you do not have access to it.";
            return RedirectToAction("Index", "Service");
        }

        var taxes = await ProductLookupHelper.GetDynamicProductTaxesAsync(_db, currentUser);
        var input = new ServiceLeadInputModel
        {
            ServiceId = service.Id,
            ServiceType = service.Type,
            PricingRange = service.PricingRange,
            DeliveryTime = service.DeliveryTime,
            TaxId = taxes.FirstOrDefault()?.Id,
            Source = LookupData.Sources.FirstOrDefault() ?? "",
            LeadStatus = LookupData.Statuses.FirstOrDefault() ?? "",
            AssignedTo = LookupData.Employees.FirstOrDefault() ?? ""
        };

        return View(await BuildServiceLeadFormAsync(service, input, currentUser));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ServiceCreate([Bind(Prefix = "Input")] ServiceLeadInputModel input, IFormFile? leadImage = null)
    {
        var currentUser = CurrentUser();
        if (!CanCreateLead(currentUser))
        {
            TempData["ErrorMessage"] = "Access Denied: You do not have permission to create leads.";
            return RedirectToAction(nameof(List));
        }

        var service = await FindVisibleServiceAsync(input.ServiceId, currentUser);
        if (service is null)
        {
            TempData["ErrorMessage"] = "Service not found or you do not have access to it.";
            return RedirectToAction("Index", "Service");
        }

        var options = await LoadServiceLeadOptionsAsync(currentUser);
        foreach (var error in ServiceLeadDetailsBuilder.ValidateSelections(input, service, options))
            ModelState.AddModelError("Input." + error.Field, error.Message);

        if (string.IsNullOrWhiteSpace(input.LeadName))
            ModelState.AddModelError("Input." + nameof(input.LeadName), "Lead name is required.");
        if (string.IsNullOrWhiteSpace(input.CompanyName))
            ModelState.AddModelError("Input." + nameof(input.CompanyName), "Company name is required.");
        if (string.IsNullOrWhiteSpace(input.MobileNumber))
            ModelState.AddModelError("Input." + nameof(input.MobileNumber), "Mobile number is required.");
        if (string.IsNullOrWhiteSpace(input.Email))
            ModelState.AddModelError("Input." + nameof(input.Email), "Email is required.");

        var taxes = await ProductLookupHelper.GetDynamicProductTaxesAsync(_db, currentUser);
        TaxMaster? selectedTax = null;
        var selectedTaxId = input.TaxId.GetValueOrDefault();
        if (selectedTaxId > 0)
        {
            selectedTax = taxes.FirstOrDefault(tax => tax.Id == selectedTaxId);
            if (selectedTax is null)
                ModelState.AddModelError("Input." + nameof(input.TaxId), "Select an active tax available to your company.");
        }

        var serviceLeadLimitError = await LeadLimitErrorAsync(currentUser?.GetEffectiveAdminId());
        if (serviceLeadLimitError != null)
            ModelState.AddModelError(string.Empty, serviceLeadLimitError);

        var leadImageError = ValidateLeadImageFile(leadImage);
        if (leadImageError != null)
            ModelState.AddModelError(string.Empty, leadImageError);

        if (!ModelState.IsValid)
            return View(await BuildServiceLeadFormAsync(service, input, currentUser));

        var lead = input.ToLead();
        lead.Location = string.Join(", ", new[] { input.Address, input.City, input.State, input.Country }
            .Where(value => !string.IsNullOrWhiteSpace(value)));
        lead.ProductId = null;
        lead.ProductDetailsJson = null;
        lead.ServiceId = service.Id;
        lead.ServiceDetailsJson = ServiceLeadDetailsBuilder.CreateSnapshot(service, input, selectedTax);
        lead.AdminId = currentUser?.GetEffectiveAdminId();
        lead.AdminCode = currentUser?.AdminCode;
        lead = LeadStore.AddLead(lead);
        await ApplyLeadImageChangeAsync(lead, leadImage, removeLeadImage: false, currentUser);

        TempData["SuccessMessage"] = "Service lead created successfully.";
        return RedirectToAction(nameof(Details), new { id = lead.LeadId });
    }

    /// <summary>
    /// Handles both Add (empty LeadId) and Edit/Reassign (existing LeadId) from the
    /// shared lead modal. Shared by both the Lead List and Assigned List pages, which
    /// each pass their own URL back in returnUrl so the user lands back where they were.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> Save(LeadInputModel Input, string? returnUrl, IFormFile? leadImage = null, bool removeLeadImage = false)
    {
        var authEmail = User.FindFirst(ClaimTypes.Email)?.Value;
        var currentUser = _db.Users.FirstOrDefault(u => u.Email == authEmail);
        bool isAdmin = User.IsInRole("Admin") || (currentUser != null && string.Equals(currentUser.Role, "Admin", StringComparison.OrdinalIgnoreCase));
        var action = string.IsNullOrWhiteSpace(Input.LeadId) ? "Create" : "Edit";

        if (!isAdmin && !PermissionChecker.HasModulePermission(_db, currentUser, "Lead List", action) &&
            !PermissionChecker.HasModulePermission(_db, currentUser, "Assigned Leads", action))
        {
            TempData["ErrorMessage"] = $"Access Denied: You do not have permission to {action.ToLower()} leads.";
            return RedirectToReturnUrl(returnUrl, "List");
        }

        Lead? existingLead = null;
        if (!string.IsNullOrWhiteSpace(Input.LeadId))
        {
            existingLead = LeadDataScope.GetVisibleLead(_db, User, Input.LeadId);
            if (existingLead is null)
            {
                TempData["ErrorMessage"] = "Lead not found or access denied.";
                return RedirectToReturnUrl(returnUrl, "List");
            }
        }

        var purchaseType = NormalizePurchaseType(Input.PurchaseType);
        if (!string.IsNullOrWhiteSpace(Input.PurchaseType) && purchaseType is null)
        {
            TempData["ErrorMessage"] = "Select a valid purchase type.";
            return RedirectToReturnUrl(returnUrl, "List");
        }
        if (Input.PurchaseItemId.HasValue && purchaseType is null)
        {
            TempData["ErrorMessage"] = "Select a purchase type before choosing an item.";
            return RedirectToReturnUrl(returnUrl, "List");
        }
        if (Input.PurchaseQuantity.HasValue && Input.PurchaseQuantity.Value < 1)
        {
            TempData["ErrorMessage"] = "Product quantity must be greater than zero.";
            return RedirectToReturnUrl(returnUrl, "List");
        }

        Input.PurchaseType = purchaseType;
        IndustryProduct? selectedItem = null;
        TaxMaster? selectedTax = null;
        var preserveExistingPurchaseSnapshot = false;
        if (Input.PurchaseItemId.HasValue)
        {
            selectedItem = await IndustryCatalogService.Products(_db, currentUser)
                .AsNoTracking()
                .Include(item => item.IndustryCategory)
                .FirstOrDefaultAsync(item =>
                    item.Id == Input.PurchaseItemId.Value &&
                    item.Kind == purchaseType &&
                    item.Status == "Active");
            preserveExistingPurchaseSnapshot =
                existingLead?.PurchaseItemId == Input.PurchaseItemId &&
                string.Equals(existingLead.PurchaseType, purchaseType, StringComparison.OrdinalIgnoreCase);
            if (selectedItem is null && !preserveExistingPurchaseSnapshot)
            {
                TempData["ErrorMessage"] = "The selected purchase item is no longer available.";
                return RedirectToReturnUrl(returnUrl, "List");
            }
            if (selectedItem?.TaxId is int selectedTaxId)
            {
                var availableTaxes = await ProductLookupHelper.GetDynamicProductTaxesAsync(_db, currentUser);
                selectedTax = availableTaxes.FirstOrDefault(tax => tax.Id == selectedTaxId);
            }
        }

        if (purchaseType == IndustryItemKinds.Service && !string.IsNullOrWhiteSpace(Input.PurchaseDuration))
        {
            var durationWasPreviouslySaved = preserveExistingPurchaseSnapshot &&
                string.Equals(existingLead?.PurchaseDuration, Input.PurchaseDuration.Trim(), StringComparison.OrdinalIgnoreCase);
            if (!durationWasPreviouslySaved)
            {
                var availableDurations = await IndustryCatalogService.Products(_db, currentUser)
                    .Where(item => item.Kind == IndustryItemKinds.Service && item.Status == "Active")
                    .Select(item => item.DeliveryTime)
                    .ToListAsync();
                if (!availableDurations.Any(duration =>
                        string.Equals(duration?.Trim(), Input.PurchaseDuration.Trim(), StringComparison.OrdinalIgnoreCase)))
                {
                    TempData["ErrorMessage"] = "Select an available service duration.";
                    return RedirectToReturnUrl(returnUrl, "List");
                }
            }
        }

        Input.PurchaseItemName = preserveExistingPurchaseSnapshot
            ? existingLead?.PurchaseItemName
            : selectedItem?.Name;
        Input.PurchaseDescription = preserveExistingPurchaseSnapshot
            ? existingLead?.PurchaseDescription
            : selectedItem?.FullDescription ?? selectedItem?.ShortDescription;
        Input.PurchaseFeatures = preserveExistingPurchaseSnapshot
            ? existingLead?.PurchaseFeatures
            : selectedItem is null ? null : JoinPurchaseFeatures(selectedItem.Features, selectedItem.Modules);
        Input.PurchasePrice = preserveExistingPurchaseSnapshot
            ? existingLead?.PurchasePrice
            : selectedItem is null ? null : GetPurchasePrice(selectedItem);
        Input.PurchaseTaxName = preserveExistingPurchaseSnapshot
            ? existingLead?.PurchaseTaxName
            : selectedItem is null ? null : selectedTax?.TaxName ?? "No Tax";
        Input.PurchaseTaxRate = preserveExistingPurchaseSnapshot
            ? existingLead?.PurchaseTaxRate
            : selectedItem is null ? null : selectedTax?.TaxRate ?? 0m;
        var taxRate = Input.PurchaseTaxRate ?? 0m;
        Input.PurchaseTax = preserveExistingPurchaseSnapshot
            ? existingLead?.PurchaseTax
            : Input.PurchasePrice.HasValue
                ? ProductLookupHelper.ComputeTaxAmount(Input.PurchasePrice.Value, taxRate)
                : null;
        Input.PurchaseTotalPrice = preserveExistingPurchaseSnapshot
            ? existingLead?.PurchaseTotalPrice
            : Input.PurchasePrice.HasValue
                ? Input.PurchasePrice.Value + (Input.PurchaseTax ?? 0m)
                : null;
        Input.PurchaseCategory = preserveExistingPurchaseSnapshot
            ? existingLead?.PurchaseCategory
            : selectedItem is null
                ? null
                : purchaseType == IndustryItemKinds.CustomSoftware
                    ? selectedItem.ProductType
                    : selectedItem.IndustryCategory?.Name;
        Input.PurchaseProjectType = purchaseType == IndustryItemKinds.CustomSoftware
            ? preserveExistingPurchaseSnapshot ? existingLead?.PurchaseProjectType : selectedItem?.ProjectType
            : null;
        Input.PurchasePlatform = purchaseType == IndustryItemKinds.CustomSoftware
            ? preserveExistingPurchaseSnapshot ? existingLead?.PurchasePlatform : selectedItem?.Platforms
            : null;
        Input.PurchaseTechnologyStack = purchaseType == IndustryItemKinds.CustomSoftware
            ? preserveExistingPurchaseSnapshot ? existingLead?.PurchaseTechnologyStack : selectedItem?.Technologies
            : null;
        Input.PurchaseItemId = selectedItem?.Id;
        Input.PurchaseQuantity = purchaseType == IndustryItemKinds.Product ? Input.PurchaseQuantity : null;
        Input.PurchaseDuration = purchaseType == IndustryItemKinds.Service
            ? string.IsNullOrWhiteSpace(Input.PurchaseDuration) ? null : Input.PurchaseDuration.Trim()
            : null;
        Input.PurchaseStartDate = purchaseType == IndustryItemKinds.Service
            ? NormalizeOptional(Input.PurchaseStartDate)
            : null;
        Input.PurchaseEndDate = purchaseType == IndustryItemKinds.Service
            ? NormalizeOptional(Input.PurchaseEndDate)
            : null;
        var preserveProductDetailsFromSharedForm =
            !Input.ProductPurchaseDetailsIncluded &&
            existingLead?.PurchaseType == IndustryItemKinds.Product;
        Input.PurchaseProductDate = purchaseType == IndustryItemKinds.Product
            ? preserveProductDetailsFromSharedForm
                ? existingLead?.PurchaseProductDate
                : NormalizeOptional(Input.PurchaseProductDate)
            : null;
        Input.PurchaseProductAdditionalRequirements = purchaseType == IndustryItemKinds.Product
            ? preserveProductDetailsFromSharedForm
                ? existingLead?.PurchaseProductAdditionalRequirements
                : NormalizeOptional(Input.PurchaseProductAdditionalRequirements)
            : null;
        Input.PurchaseExpectedDeliveryDate = purchaseType == IndustryItemKinds.CustomSoftware
            ? NormalizeOptional(Input.PurchaseExpectedDeliveryDate)
            : null;
        Input.PurchaseAdditionalRequirements = purchaseType == IndustryItemKinds.Service
            ? NormalizeOptional(Input.PurchaseAdditionalRequirements)
            : null;
        Input.CustomRequirements = purchaseType == IndustryItemKinds.CustomSoftware
            ? NormalizeOptional(Input.CustomRequirements)
            : null;

        var leadImageError = ValidateLeadImageFile(leadImage);
        if (leadImageError != null)
        {
            TempData["ErrorMessage"] = leadImageError;
            return RedirectToReturnUrl(returnUrl, "List");
        }

        if (string.IsNullOrWhiteSpace(Input.LeadId))
        {
            // Non-admin roles can only create leads assigned to themselves.
            if (!PermissionChecker.IsAdmin(User, currentUser))
                Input.AssignedTo = currentUser?.Name ?? User.Identity?.Name ?? "";
            else if (string.IsNullOrWhiteSpace(Input.AssignedTo))
                Input.AssignedTo = currentUser?.Name ?? User.Identity?.Name ?? "";
            var effectiveAdminId = currentUser?.GetEffectiveAdminId();
            var leadLimitError = await LeadLimitErrorAsync(effectiveAdminId);
            if (leadLimitError != null)
            {
                TempData["ErrorMessage"] = leadLimitError;
                return RedirectToReturnUrl(returnUrl, "List");
            }
            var lead = Input.ToLead();
            lead.AdminId = effectiveAdminId;
            lead.AdminCode = currentUser?.AdminCode;
            lead = LeadStore.AddLead(lead);
            await ApplyLeadImageChangeAsync(lead, leadImage, removeLeadImage: false, currentUser);
            TempData["SuccessMessage"] = "Lead created successfully.";
        }
        else
        {
            if (string.IsNullOrWhiteSpace(Input.AssignedTo))
                Input.AssignedTo = existingLead?.AssignedTo;
            LeadStore.UpdateLead(Input.ToLead());
            if (existingLead != null)
                await ApplyLeadImageChangeAsync(existingLead, leadImage, removeLeadImage, currentUser);
            TempData["SuccessMessage"] = "Lead updated successfully.";
        }

        return RedirectToReturnUrl(returnUrl, "List");
    }

    private static string? ValidateLeadImageFile(IFormFile? file)
    {
        if (file == null || file.Length == 0) return null;
        if (file.Length > 5 * 1024 * 1024)
            return "Lead image size must be 5 MB or less.";
        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (ext is not (".jpg" or ".jpeg" or ".png" or ".webp"))
            return "Unsupported image type. Allowed formats: JPG, JPEG, PNG, WEBP.";
        return null;
    }

    private async Task ApplyLeadImageChangeAsync(Lead lead, IFormFile? leadImage, bool removeLeadImage, UserRoleEntry? currentUser)
    {
        var hasNewImage = leadImage != null && leadImage.Length > 0;
        if (!removeLeadImage && !hasNewImage) return;

        if (lead.Images.Count > 0)
        {
            foreach (var existingImg in lead.Images.ToList())
            {
                await _fileStorage.DeleteAsync(existingImg.ImagePath);
                _db.LeadImages.Remove(existingImg);
            }
            lead.Images.Clear();
        }

        if (hasNewImage)
        {
            var imagePath = await _fileStorage.SaveAsync(leadImage!, "lead-images");
            var newImage = new LeadImage
            {
                LeadId = lead.Id,
                AdminId = lead.AdminId,
                ImagePath = imagePath,
                FileName = Path.GetFileName(leadImage!.FileName),
                UploadedBy = currentUser?.Name ?? User.Identity?.Name ?? "",
                UploadedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm")
            };
            lead.Images.Add(newImage);
            _db.LeadImages.Add(newImage);
        }

        await _db.SaveChangesAsync();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpgradePlan(int planId, string? returnUrl)
    {
        var authEmail = User.FindFirst(ClaimTypes.Email)?.Value;
        var currentUser = _db.Users.FirstOrDefault(u => u.Email == authEmail);
        var effectiveAdminId = currentUser?.GetEffectiveAdminId();
        if (!effectiveAdminId.HasValue || effectiveAdminId.Value <= 0)
        {
            TempData["ErrorMessage"] = "Unable to identify company account.";
            return RedirectToReturnUrl(returnUrl, "List");
        }

        var plan = await _db.SubscriptionPlans.FirstOrDefaultAsync(p => p.Id == planId && p.IsActive);
        if (plan == null)
        {
            TempData["ErrorMessage"] = "Invalid subscription plan selected.";
            return RedirectToReturnUrl(returnUrl, "List");
        }

        // If it's a paid plan, redirect to the Subscribe checkout page to pay via Razorpay or Bank Transfer
        if (plan.Price > 0)
        {
            return RedirectToAction("Subscribe", "Subscription", new { id = plan.Id });
        }

        var orderResult = await _paymentService.CreateSubscriptionOrderAsync(effectiveAdminId.Value, plan.Id);
        var (success, msg) = await _paymentService.VerifyAndActivateSubscriptionAsync(
            orderResult.OrderId,
            "",
            "",
            effectiveAdminId.Value,
            plan.Id);

        if (success)
        {
            TempData["SuccessMessage"] = $"Plan upgraded successfully to {plan.Name}! Up to {plan.MaxTeamMembers} Users.";
        }
        else
        {
            TempData["ErrorMessage"] = $"Plan upgrade failed: {msg}";
        }

        return RedirectToReturnUrl(returnUrl, "List");
    }

    [HttpPost]
    public async Task<IActionResult> Delete(string id, string? returnUrl)
    {
        var authEmail = User.FindFirst(ClaimTypes.Email)?.Value;
        var currentUser = _db.Users.FirstOrDefault(u => u.Email == authEmail);
        bool isAdmin = User.IsInRole("Admin") || (currentUser != null && string.Equals(currentUser.Role, "Admin", StringComparison.OrdinalIgnoreCase));

        if (!isAdmin && !PermissionChecker.HasModulePermission(_db, currentUser, "Lead List", "Delete") &&
            !PermissionChecker.HasModulePermission(_db, currentUser, "Assigned Leads", "Delete"))
        {
            TempData["ErrorMessage"] = "Access Denied: You do not have permission to delete leads.";
            return RedirectToReturnUrl(returnUrl, "List");
        }

        var existing = LeadDataScope.GetVisibleLead(_db, User, id);
        if (existing is not null)
        {
            foreach (var img in existing.Images.ToList())
                await _fileStorage.DeleteAsync(img.ImagePath);
        }

        LeadStore.DeleteLead(id);
        return RedirectToReturnUrl(returnUrl, "List");
    }

    /// <summary>Logs a new call against the lead and returns to the Call tab.</summary>
    [HttpPost]
    public IActionResult AddCall(string leadId, string callDate, string callTime, string? callType, string callStatus, string? duration, string? remarks, string? remark)
    {
        var lead = LeadDataScope.GetVisibleLead(_db, User, leadId);
        if (lead is null) return RedirectToAction("List");

        var remarkText = !string.IsNullOrWhiteSpace(remark) ? remark : (remarks ?? "");

        if (!string.IsNullOrWhiteSpace(callDate) && !string.IsNullOrWhiteSpace(callTime) && !string.IsNullOrWhiteSpace(callStatus))
        {
            lead.CallHistory.Add(new CallHistoryEntry
            {
                CallDate = callDate,
                CallTime = callTime,
                CallType = string.IsNullOrWhiteSpace(callType) ? "Outgoing" : callType,
                CallStatus = callStatus,
                Duration = duration ?? "",
                Employee = lead.AssignedTo,
                Notes = remarkText
            });
            DbAccessor.Db.SaveChanges();
        }

        return RedirectToAction("Details", new { id = leadId, tab = "call" });
    }

    /// <summary>Logs a new follow-up against the lead and returns to the Follow-up tab.</summary>
    [HttpPost]
    public IActionResult AddFollowUp(string leadId, string followUpDate, string? nextFollowUpDate, string followUpTime, string status, string? remarks, string? followUpType = "Call")
    {
        var lead = LeadDataScope.GetVisibleLead(_db, User, leadId);
        if (lead is null) return RedirectToAction("List");

        if (!string.IsNullOrWhiteSpace(followUpDate) && !string.IsNullOrWhiteSpace(followUpTime) && !string.IsNullOrWhiteSpace(status))
        {
            lead.FollowUps.Add(new FollowUpEntry
            {
                FollowUpDate = followUpDate,
                NextFollowUpDate = nextFollowUpDate ?? "",
                FollowUpTime = followUpTime,
                FollowUpType = string.IsNullOrWhiteSpace(followUpType) ? "Call" : followUpType,
                AssignedEmployee = lead.AssignedTo,
                Status = status,
                Remarks = remarks ?? ""
            });

            // Keep the lead's "next follow-up" quick-glance field in sync with the latest entry.
            lead.FollowUpDate = nextFollowUpDate ?? followUpDate;
            DbAccessor.Db.SaveChanges();
        }

        return RedirectToAction("Details", new { id = leadId, tab = "followup" });
    }

    /// <summary>Logs a new visit against the lead and returns to the Visit tab.</summary>
    [HttpPost]
    public IActionResult AddVisit(string leadId, string visitDate, string visitTime, string visitLocation, string? employee, string? outcome, string? conversation, string? remarks)
    {
        var lead = LeadDataScope.GetVisibleLead(_db, User, leadId);
        if (lead is null) return RedirectToAction("List");

        if (!string.IsNullOrWhiteSpace(visitDate) && !string.IsNullOrWhiteSpace(visitTime) && !string.IsNullOrWhiteSpace(visitLocation))
        {
            lead.Visits.Add(new VisitEntry
            {
                VisitDate = visitDate,
                VisitTime = visitTime,
                VisitLocation = visitLocation,
                Employee = !string.IsNullOrWhiteSpace(employee) ? employee : (lead.AssignedTo ?? ""),
                Outcome = !string.IsNullOrWhiteSpace(outcome) ? outcome : "Interested",
                Conversation = conversation ?? "",
                Remarks = remarks ?? ""
            });
            DbAccessor.Db.SaveChanges();
        }

        return RedirectToAction("Details", new { id = leadId, tab = "visit" });
    }

    /// <summary>Adds a new requirement (with optional image) against the lead and returns to the Requirement tab.</summary>
    [HttpPost]
    public async Task<IActionResult> AddRequirement(
        string leadId,
        string? title, string? description, string? priority, string? expectedDate, string? budget, string? status, IFormFile? pdf, IFormFile? image,
        List<string>? category, List<string>? items, List<string>? location,
        List<string>? h1, List<string>? h2, List<string>? h3,
        List<string>? w1, List<string>? w2, List<string>? w3,
        List<string>? types, List<string>? glass, List<string>? topology)
    {
        var lead = LeadDataScope.GetVisibleLead(_db, User, leadId);
        if (lead is null) return RedirectToAction("List");

        var counts = new[] {
            category?.Count ?? 0,
            items?.Count ?? 0,
            location?.Count ?? 0,
            h1?.Count ?? 0,
            h2?.Count ?? 0,
            h3?.Count ?? 0,
            w1?.Count ?? 0,
            w2?.Count ?? 0,
            w3?.Count ?? 0,
            types?.Count ?? 0,
            glass?.Count ?? 0,
            topology?.Count ?? 0
        };
        var count = counts.Max();

        if (count > 0)
        {
            var uploadsFolder = Path.Combine(FinanceAttachmentService.UploadsPath, "requirements", "pdfs");

            for (int i = 0; i < count; i++)
            {
                var cat = category?.ElementAtOrDefault(i)?.Trim() ?? "";
                var itm = items?.ElementAtOrDefault(i)?.Trim() ?? "";
                var loc = location?.ElementAtOrDefault(i)?.Trim() ?? "";
                var _h1 = h1?.ElementAtOrDefault(i)?.Trim() ?? "";
                var _h2 = h2?.ElementAtOrDefault(i)?.Trim() ?? "";
                var _h3 = h3?.ElementAtOrDefault(i)?.Trim() ?? "";
                var _w1 = w1?.ElementAtOrDefault(i)?.Trim() ?? "";
                var _w2 = w2?.ElementAtOrDefault(i)?.Trim() ?? "";
                var _w3 = w3?.ElementAtOrDefault(i)?.Trim() ?? "";
                var typ = types?.ElementAtOrDefault(i)?.Trim() ?? "";
                var gls = glass?.ElementAtOrDefault(i)?.Trim() ?? "";
                var top = topology?.ElementAtOrDefault(i)?.Trim() ?? "";

                // Skip completely empty items
                if (string.IsNullOrWhiteSpace(cat) && string.IsNullOrWhiteSpace(itm) &&
                    string.IsNullOrWhiteSpace(loc) && string.IsNullOrWhiteSpace(_h1) &&
                    string.IsNullOrWhiteSpace(_h2) && string.IsNullOrWhiteSpace(_h3) &&
                    string.IsNullOrWhiteSpace(_w1) && string.IsNullOrWhiteSpace(_w2) &&
                    string.IsNullOrWhiteSpace(_w3) && string.IsNullOrWhiteSpace(typ) &&
                    string.IsNullOrWhiteSpace(gls) && string.IsNullOrWhiteSpace(top))
                {
                    continue;
                }

                string attachmentPath = "";
                string attachmentFileName = "";
                var file = Request.Form.Files.GetFile($"requirementPdf_{i}")
                           ?? Request.Form.Files.GetFile($"requirementPdf[{i}]");

                if (file is not null && file.Length > 0)
                {
                    var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
                    if (ext == ".pdf" && file.Length <= 10 * 1024 * 1024)
                    {
                        Directory.CreateDirectory(uploadsFolder);
                        var fileName = $"{Guid.NewGuid()}{ext}";
                        var filePath = Path.Combine(uploadsFolder, fileName);
                        await using (var stream = new FileStream(filePath, FileMode.Create))
                            await file.CopyToAsync(stream);
                        attachmentPath = $"/uploads/requirements/pdfs/{fileName}";
                        attachmentFileName = file.FileName;
                    }
                }

                // Build Item Title
                string itemTitle;
                if (!string.IsNullOrWhiteSpace(cat) && !string.IsNullOrWhiteSpace(itm))
                    itemTitle = $"{cat} — {itm}";
                else if (!string.IsNullOrWhiteSpace(itm))
                    itemTitle = itm;
                else if (!string.IsNullOrWhiteSpace(cat))
                    itemTitle = cat;
                else
                    itemTitle = $"Requirement Item #{i + 1}";

                // Build Description with location, dimensions, types, glass, topology
                var descParts = new List<string>();
                if (!string.IsNullOrWhiteSpace(loc)) descParts.Add($"Location: {loc}");

                var hParts = new List<string>();
                if (!string.IsNullOrWhiteSpace(_h1)) hParts.Add($"H1: {_h1}");
                if (!string.IsNullOrWhiteSpace(_h2)) hParts.Add($"H2: {_h2}");
                if (!string.IsNullOrWhiteSpace(_h3)) hParts.Add($"H3: {_h3}");
                if (hParts.Count > 0) descParts.Add($"Height: {string.Join(", ", hParts)}");

                var wParts = new List<string>();
                if (!string.IsNullOrWhiteSpace(_w1)) wParts.Add($"W1: {_w1}");
                if (!string.IsNullOrWhiteSpace(_w2)) wParts.Add($"W2: {_w2}");
                if (!string.IsNullOrWhiteSpace(_w3)) wParts.Add($"W3: {_w3}");
                if (wParts.Count > 0) descParts.Add($"Width: {string.Join(", ", wParts)}");

                if (!string.IsNullOrWhiteSpace(typ)) descParts.Add($"Types: {typ}");
                if (!string.IsNullOrWhiteSpace(gls)) descParts.Add($"Glass: {gls}");
                if (!string.IsNullOrWhiteSpace(top)) descParts.Add($"Topology: {top}");

                lead.Requirements.Add(new RequirementEntry
                {
                    Title = itemTitle,
                    Description = string.Join(" | ", descParts),
                    Priority = priority ?? "Medium",
                    ExpectedDate = expectedDate ?? "",
                    Budget = budget ?? "",
                    Status = status ?? "New",
                    AttachmentPath = attachmentPath,
                    AttachmentFileName = attachmentFileName,
                    ItemName = itm,
                    RequirementType = cat
                });
            }

            return RedirectToAction("Details", new { id = leadId, tab = "requirement" });
        }

        // Backward compatibility for legacy single-form posts
        if (!string.IsNullOrWhiteSpace(title))
        {
            string attachmentPath = "";
            string attachmentFileName = "";
            if (pdf is not null && pdf.Length > 0)
            {
                var ext = Path.GetExtension(pdf.FileName).ToLowerInvariant();
                if (ext == ".pdf" && pdf.Length <= 10 * 1024 * 1024)
                {
                    var uploadsFolder = Path.Combine(FinanceAttachmentService.UploadsPath, "requirements", "pdfs");
                    Directory.CreateDirectory(uploadsFolder);
                    var fileName = $"{Guid.NewGuid()}{ext}";
                    var filePath = Path.Combine(uploadsFolder, fileName);
                    await using (var stream = new FileStream(filePath, FileMode.Create))
                        await pdf.CopyToAsync(stream);
                    attachmentPath = $"/uploads/requirements/pdfs/{fileName}";
                    attachmentFileName = pdf.FileName;
                }
            }

            string imagePath = "";
            if (image is not null && image.Length > 0)
            {
                var allowedExtensions = new[] { ".jpg", ".jpeg", ".png", ".gif", ".webp" };
                var ext = Path.GetExtension(image.FileName).ToLowerInvariant();
                if (allowedExtensions.Contains(ext))
                {
                    var uploadsFolder = Path.Combine(FinanceAttachmentService.UploadsPath, "requirements");
                    Directory.CreateDirectory(uploadsFolder);
                    var fileName = $"{Guid.NewGuid()}{ext}";
                    var filePath = Path.Combine(uploadsFolder, fileName);
                    using (var stream = new FileStream(filePath, FileMode.Create))
                    {
                        await image.CopyToAsync(stream);
                    }
                    imagePath = $"/uploads/requirements/{fileName}";
                }
            }

            lead.Requirements.Add(new RequirementEntry
            {
                Title = title,
                Description = description ?? "",
                Priority = priority ?? "Medium",
                ExpectedDate = expectedDate ?? "",
                Budget = budget ?? "",
                Status = status ?? "New",
                ImagePath = imagePath,
                AttachmentPath = attachmentPath,
                AttachmentFileName = attachmentFileName
            });
        }

        return RedirectToAction("Details", new { id = leadId, tab = "requirement" });
    }

    /// <summary>Assigns or re-assigns the lead to an employee and logs the change.</summary>
    [HttpPost]
    public IActionResult AssignLead(string leadId, string assignedEmployee, string assignmentDate, string? remarks)
    {
        var lead = LeadDataScope.GetVisibleLead(_db, User, leadId);
        if (lead is null) return RedirectToAction("List");

        if (!string.IsNullOrWhiteSpace(assignedEmployee) && !string.IsNullOrWhiteSpace(assignmentDate))
        {
            lead.AssignmentHistory.Add(new AssignmentEntry
            {
                AssignedEmployee = assignedEmployee,
                AssignmentDate = assignmentDate,
                Remarks = remarks ?? ""
            });

            lead.AssignedTo = assignedEmployee;
            lead.AssignedDate = assignmentDate;
        }

        return RedirectToAction("Details", new { id = leadId, tab = "assign" });
    }

    // ===================== FINANCE: ESTIMATION =====================

    /// <summary>Creates a new Estimation, or updates an existing one when 'number' is supplied. Always linked to leadId.</summary>
    /// <summary>
    /// True when the finance form was posted from a Finance list page (Estimation/Quotation/Proposal List)
    /// that wants the user sent back there after saving. Only local URLs are accepted.
    /// </summary>
    private bool IsLocalReturnUrl(string? returnUrl) =>
        !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl);

    [HttpPost]
    public async Task<IActionResult> SaveEstimation(string leadId, string? number, string? date, string? projectRequirement,
        List<string>? itemName, List<string>? itemQty, List<string>? itemRate,
        string? discount, string? tax, string? validUntil, string? terms, string? notes, string? status, IFormFile? attachment,
        string? taxRate, string? taxName, string? taxType, string? returnUrl = null)
    {
        var lead = LeadDataScope.GetVisibleLead(_db, User, leadId);
        if (lead is null)
        {
            if (IsLocalReturnUrl(returnUrl))
            {
                TempData["FinanceListError"] = "Please select a valid lead.";
                return LocalRedirect(returnUrl!);
            }
            return RedirectToAction("List");
        }

        var items = BuildLineItems(itemName, itemQty, itemRate);
        var subtotal = items.Sum(i => ParseDec(i.Amount));
        var discountVal = ParseDec(discount);
        var taxable = Math.Max(0, subtotal - discountVal);
        var rateVal = ParseDec(taxRate);
        var taxVal = rateVal > 0 ? (taxable * (rateVal / 100m)) : ParseDec(tax);
        var total = taxable + taxVal;

        var existing = string.IsNullOrWhiteSpace(number) ? null : lead.Estimations.FirstOrDefault(e => e.Number == number);
        var entry = existing ?? new EstimationEntry { Number = LeadStore.NextEstimationNumber() };

        var (attPath, attName, attError) = await FinanceAttachmentService.SaveAsync(attachment, "estimations");
        if (attError is not null)
        {
            if (IsLocalReturnUrl(returnUrl))
            {
                TempData["FinanceListError"] = attError;
                return LocalRedirect(returnUrl!);
            }
            TempData["EstimationError"] = attError;
            return RedirectToAction("Details", new { id = leadId, tab = "finance", subtab = "estimation" });
        }
        if (!string.IsNullOrWhiteSpace(attPath))
        {
            // Replacing an existing attachment — remove the old file so uploads don't pile up.
            FinanceAttachmentService.Delete(entry.AttachmentPath);
            entry.AttachmentPath = attPath;
            entry.AttachmentFileName = attName;
        }

        entry.Date = !string.IsNullOrWhiteSpace(date) ? date : (!string.IsNullOrWhiteSpace(entry.Date) ? entry.Date : DateTime.UtcNow.ToString("yyyy-MM-dd"));
        entry.LeadCustomer = $"{lead.LeadName} ({lead.CompanyName})";
        if (projectRequirement != null) entry.ProjectRequirement = projectRequirement;
        if (items.Count > 0 || existing is null) entry.Items = items;
        if (subtotal > 0 || existing is null) entry.Subtotal = subtotal.ToString("0.##");
        if (discount != null) entry.Discount = discount;
        entry.Tax = taxVal.ToString("0.##");
        if (!string.IsNullOrWhiteSpace(taxRate)) entry.TaxRate = taxRate;
        if (!string.IsNullOrWhiteSpace(taxName)) entry.TaxName = taxName;
        if (!string.IsNullOrWhiteSpace(taxType)) entry.TaxType = taxType;
        if (total > 0 || existing is null) entry.Total = total.ToString("0.##");
        if (validUntil != null) entry.ValidUntil = validUntil;
        if (terms != null) entry.TermsConditions = terms;
        entry.Notes = notes ?? "";
        entry.Status = !string.IsNullOrWhiteSpace(status) ? status : (!string.IsNullOrWhiteSpace(entry.Status) ? entry.Status : "Draft");
        entry.AdminId = lead.AdminId;

        if (existing is null) lead.Estimations.Add(entry);

        if (IsLocalReturnUrl(returnUrl))
        {
            TempData["FinanceListMessage"] = $"Estimation {entry.Number} saved for {lead.LeadName}.";
            return LocalRedirect(returnUrl!);
        }
        return RedirectToAction("Details", new { id = leadId, tab = "finance", subtab = "estimation" });
    }

    [HttpPost]
    public IActionResult DeleteEstimation(string leadId, string number)
    {
        var lead = LeadDataScope.GetVisibleLead(_db, User, leadId);
        if (lead is not null)
        {
            var existing = lead.Estimations.FirstOrDefault(e => e.Number == number);
            if (existing is not null)
            {
                FinanceAttachmentService.Delete(existing.AttachmentPath);
                lead.Estimations.Remove(existing);
            }
        }
        return RedirectToAction("Details", new { id = leadId, tab = "finance", subtab = "estimation" });
    }

    // ===================== FINANCE: QUOTATION =====================

    /// <summary>Creates a new Quotation, or updates an existing one when 'number' is supplied. Always linked to leadId.</summary>
    [HttpPost]
    public async Task<IActionResult> SaveQuotation(string leadId, string? number, string? date, string? projectRequirement,
        List<string>? itemName, List<string>? itemQty, List<string>? itemRate,
        string? discount, string? tax, string? validUntil, string? terms, string? notes, string? status, IFormFile? attachment,
        string? taxRate, string? taxName, string? taxType, string? returnUrl = null)
    {
        var lead = LeadDataScope.GetVisibleLead(_db, User, leadId);
        if (lead is null)
        {
            if (IsLocalReturnUrl(returnUrl))
            {
                TempData["FinanceListError"] = "Please select a valid lead.";
                return LocalRedirect(returnUrl!);
            }
            return RedirectToAction("List");
        }

        var items = BuildLineItems(itemName, itemQty, itemRate);
        var subtotal = items.Sum(i => ParseDec(i.Amount));
        var discountVal = ParseDec(discount);
        var taxable = Math.Max(0, subtotal - discountVal);
        var rateVal = ParseDec(taxRate);
        var taxVal = rateVal > 0 ? (taxable * (rateVal / 100m)) : ParseDec(tax);
        var grandTotal = taxable + taxVal;

        var existing = string.IsNullOrWhiteSpace(number) ? null : lead.Quotations.FirstOrDefault(q => q.Number == number);
        var entry = existing ?? new QuotationEntry { Number = LeadStore.NextQuotationNumber() };

        var (attPath, attName, attError) = await FinanceAttachmentService.SaveAsync(attachment, "quotations");
        if (attError is not null)
        {
            if (IsLocalReturnUrl(returnUrl))
            {
                TempData["FinanceListError"] = attError;
                return LocalRedirect(returnUrl!);
            }
            TempData["QuotationError"] = attError;
            return RedirectToAction("Details", new { id = leadId, tab = "finance", subtab = "quotation" });
        }
        if (!string.IsNullOrWhiteSpace(attPath))
        {
            FinanceAttachmentService.Delete(entry.AttachmentPath);
            entry.AttachmentPath = attPath;
            entry.AttachmentFileName = attName;
        }

        entry.Date = !string.IsNullOrWhiteSpace(date) ? date : (!string.IsNullOrWhiteSpace(entry.Date) ? entry.Date : DateTime.UtcNow.ToString("yyyy-MM-dd"));
        entry.LeadCustomer = $"{lead.LeadName} ({lead.CompanyName})";
        if (projectRequirement != null) entry.ProjectRequirement = projectRequirement;
        if (items.Count > 0 || existing is null) entry.Items = items;
        if (subtotal > 0 || existing is null) entry.Subtotal = subtotal.ToString("0.##");
        if (discount != null) entry.Discount = discount;
        entry.Tax = taxVal.ToString("0.##");
        if (!string.IsNullOrWhiteSpace(taxRate)) entry.TaxRate = taxRate;
        if (!string.IsNullOrWhiteSpace(taxName)) entry.TaxName = taxName;
        if (!string.IsNullOrWhiteSpace(taxType)) entry.TaxType = taxType;
        if (grandTotal > 0 || existing is null) entry.GrandTotal = grandTotal.ToString("0.##");
        if (validUntil != null) entry.ValidUntil = validUntil;
        if (terms != null) entry.TermsConditions = terms;
        entry.Notes = notes ?? "";
        entry.Status = !string.IsNullOrWhiteSpace(status) ? status : (!string.IsNullOrWhiteSpace(entry.Status) ? entry.Status : "Draft");
        entry.AdminId = lead.AdminId;

        if (existing is null) lead.Quotations.Add(entry);

        if (IsLocalReturnUrl(returnUrl))
        {
            TempData["FinanceListMessage"] = $"Quotation {entry.Number} saved for {lead.LeadName}.";
            return LocalRedirect(returnUrl!);
        }
        return RedirectToAction("Details", new { id = leadId, tab = "finance", subtab = "quotation" });
    }

    [HttpPost]
    public IActionResult DeleteQuotation(string leadId, string number)
    {
        var lead = LeadDataScope.GetVisibleLead(_db, User, leadId);
        if (lead is not null)
        {
            var existing = lead.Quotations.FirstOrDefault(q => q.Number == number);
            if (existing is not null)
            {
                FinanceAttachmentService.Delete(existing.AttachmentPath);
                lead.Quotations.Remove(existing);
            }
        }
        return RedirectToAction("Details", new { id = leadId, tab = "finance", subtab = "quotation" });
    }

    // ===================== FINANCE: PROPOSAL =====================

    /// <summary>Creates a new Proposal, or updates an existing one when 'number' is supplied. Always linked to leadId.</summary>
    [HttpPost]
    public async Task<IActionResult> SaveProposal(string leadId, string? number, string? date, string? projectRequirement,
        string? title, string? scopeOfWork, string? description, string? deliverables, string? timeline,
        string? budget, string? terms, string? notes, string? status, IFormFile? attachment,
        string? taxRate, string? taxName, string? taxType, string? returnUrl = null)
    {
        var lead = LeadDataScope.GetVisibleLead(_db, User, leadId);
        if (lead is null)
        {
            if (IsLocalReturnUrl(returnUrl))
            {
                TempData["FinanceListError"] = "Please select a valid lead.";
                return LocalRedirect(returnUrl!);
            }
            return RedirectToAction("List");
        }

        var existing = string.IsNullOrWhiteSpace(number) ? null : lead.Proposals.FirstOrDefault(p => p.Number == number);
        var entry = existing ?? new ProposalEntry { Number = LeadStore.NextProposalNumber() };

        var (attPath, attName, attError) = await FinanceAttachmentService.SaveAsync(attachment, "proposals");
        if (attError is not null)
        {
            if (IsLocalReturnUrl(returnUrl))
            {
                TempData["FinanceListError"] = attError;
                return LocalRedirect(returnUrl!);
            }
            TempData["ProposalError"] = attError;
            return RedirectToAction("Details", new { id = leadId, tab = "finance", subtab = "proposal" });
        }
        if (!string.IsNullOrWhiteSpace(attPath))
        {
            FinanceAttachmentService.Delete(entry.AttachmentPath);
            entry.AttachmentPath = attPath;
            entry.AttachmentFileName = attName;
        }

        entry.Date = !string.IsNullOrWhiteSpace(date) ? date : (!string.IsNullOrWhiteSpace(entry.Date) ? entry.Date : DateTime.UtcNow.ToString("yyyy-MM-dd"));
        entry.LeadCustomer = $"{lead.LeadName} ({lead.CompanyName})";
        if (projectRequirement != null) entry.ProjectRequirement = projectRequirement;
        entry.Title = !string.IsNullOrWhiteSpace(title) ? title : (!string.IsNullOrWhiteSpace(entry.Title) ? entry.Title : "Proposal");
        if (scopeOfWork != null) entry.ScopeOfWork = scopeOfWork;
        entry.Description = description ?? (notes ?? "");
        if (deliverables != null) entry.Deliverables = deliverables;
        if (timeline != null) entry.Timeline = timeline;
        if (budget != null) entry.Budget = budget;
        if (!string.IsNullOrWhiteSpace(taxRate)) entry.TaxRate = taxRate;
        if (!string.IsNullOrWhiteSpace(taxName)) entry.TaxName = taxName;
        if (!string.IsNullOrWhiteSpace(taxType)) entry.TaxType = taxType;
        if (terms != null) entry.TermsConditions = terms;
        entry.Notes = notes ?? (description ?? "");
        entry.Status = !string.IsNullOrWhiteSpace(status) ? status : (!string.IsNullOrWhiteSpace(entry.Status) ? entry.Status : "Draft");
        entry.AdminId = lead.AdminId;

        if (existing is null) lead.Proposals.Add(entry);

        if (IsLocalReturnUrl(returnUrl))
        {
            TempData["FinanceListMessage"] = $"Proposal {entry.Number} saved for {lead.LeadName}.";
            return LocalRedirect(returnUrl!);
        }
        return RedirectToAction("Details", new { id = leadId, tab = "finance", subtab = "proposal" });
    }

    [HttpPost]
    public IActionResult DeleteProposal(string leadId, string number)
    {
        var lead = LeadDataScope.GetVisibleLead(_db, User, leadId);
        if (lead is not null)
        {
            var existing = lead.Proposals.FirstOrDefault(p => p.Number == number);
            if (existing is not null)
            {
                FinanceAttachmentService.Delete(existing.AttachmentPath);
                lead.Proposals.Remove(existing);
            }
        }
        return RedirectToAction("Details", new { id = leadId, tab = "finance", subtab = "proposal" });
    }

    private static decimal ParseDec(string? s) => decimal.TryParse(s, out var v) ? v : 0;

    /// <summary>Builds the Items/Services line-item list from the parallel form arrays posted by the Finance forms.</summary>
    private static List<FinanceLineItem> BuildLineItems(List<string>? names, List<string>? qtys, List<string>? rates)
    {
        var items = new List<FinanceLineItem>();
        if (names is null) return items;

        for (int i = 0; i < names.Count; i++)
        {
            var name = names[i];
            if (string.IsNullOrWhiteSpace(name)) continue;

            var qty = (qtys is not null && i < qtys.Count) ? qtys[i] : "";
            var rate = (rates is not null && i < rates.Count) ? rates[i] : "";
            var amount = ParseDec(qty) * ParseDec(rate);

            items.Add(new FinanceLineItem { ItemName = name, Quantity = qty, Rate = rate, Amount = amount.ToString("0.##") });
        }

        return items;
    }

    private UserRoleEntry? CurrentUser() => PermissionChecker.GetCurrentUser(_db, User);

    private static string? NormalizePurchaseType(string? purchaseType) =>
        IndustryItemKinds.All.FirstOrDefault(kind =>
            string.Equals(kind, purchaseType?.Trim(), StringComparison.OrdinalIgnoreCase));

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static decimal? GetPurchasePrice(IndustryProduct item) =>
        item.DevelopmentPrice ?? item.HourlyRate ?? item.MonthlyMaintenancePrice;

    private static string? JoinPurchaseFeatures(string? features, string? modules)
    {
        var parts = new[] { features, modules }
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value!.Trim());
        var joined = string.Join(Environment.NewLine, parts);
        return string.IsNullOrWhiteSpace(joined) ? null : joined;
    }

    private bool CanCreateLead(UserRoleEntry? currentUser) =>
        PermissionChecker.IsAdmin(User, currentUser) ||
        PermissionChecker.IsSuperAdmin(User, currentUser) ||
        PermissionChecker.HasModulePermission(_db, currentUser, "Lead List", "Create") ||
        PermissionChecker.HasModulePermission(_db, currentUser, "Assigned Leads", "Create");

    private async Task<Product?> FindVisibleProductAsync(int productId, UserRoleEntry? currentUser) =>
        await ProductDataScope.Products(_db, currentUser)
            .Include(product => product.Plans)
            .ThenInclude(plan => plan.Pricings)
            .AsSplitQuery()
            .FirstOrDefaultAsync(product => product.Id == productId);

    private Task<PortfolioService?> FindVisibleServiceAsync(int serviceId, UserRoleEntry? currentUser) =>
        ProductDataScope.Services(_db, currentUser)
            .AsNoTracking()
            .FirstOrDefaultAsync(service => service.Id == serviceId);

    private async Task<Dictionary<string, List<ServiceOption>>> LoadServiceLeadOptionsAsync(UserRoleEntry? currentUser)
    {
        var options = await ProductDataScope.ServiceOptions(_db, currentUser)
            .AsNoTracking()
            .OrderBy(option => option.SortOrder)
            .ThenBy(option => option.Value)
            .ToListAsync();
        return options
            .GroupBy(option => option.Category)
            .ToDictionary(group => group.Key, group => group.ToList());
    }

    private async Task<ServiceLeadFormViewModel> BuildServiceLeadFormAsync(
        PortfolioService service,
        ServiceLeadInputModel input,
        UserRoleEntry? currentUser)
    {
        ViewData["Title"] = "Add Service Lead";
        ViewData["ActivePage"] = "LeadList";
        return new ServiceLeadFormViewModel
        {
            Input = input,
            Service = service,
            ServiceFields = ServiceLeadDetailsBuilder.BuildFormFields(
                service,
                await LoadServiceLeadOptionsAsync(currentUser),
                input),
            Taxes = await ProductLookupHelper.GetDynamicProductTaxesAsync(_db, currentUser)
        };
    }

    private async Task<ProductLeadFormViewModel> BuildProductLeadFormAsync(
        Product product,
        ProductLeadInputModel input,
        UserRoleEntry? currentUser)
    {
        var categories = await ProductLookupHelper.GetDynamicCategoriesAsync(_db, currentUser);
        var serviceTypes = await ProductLookupHelper.GetDynamicServiceTypesAsync(_db, currentUser);
        var taxes = await ProductLookupHelper.GetDynamicProductTaxesAsync(_db, currentUser);

        ViewData["Title"] = "Add Product Lead";
        ViewData["ActivePage"] = "LeadList";
        var productPlans = ProductLookupHelper.GetProductPlans(product);
        return new ProductLeadFormViewModel
        {
            Input = input,
            Product = product,
            ProductPlans = productPlans,
            ProductFields = ProductLeadDetailsBuilder.BuildFormFields(product, categories, serviceTypes, taxes)
                .Select(field => field.Name switch
                {
                    nameof(ProductInputModel.Category) => field with
                    {
                        SelectedOptionValue = input.ProductCategory ?? product.Category
                    },
                    nameof(ProductInputModel.ServiceType) => field with
                    {
                        SelectedOptionValue = input.ProductServiceType ?? product.ServiceType
                    },
                    _ => field
                })
                .Where(field => field.Name is not nameof(ProductInputModel.Image)
                    and not nameof(ProductInputModel.PdfFile)
                    and not nameof(ProductInputModel.Url)
                    and not nameof(ProductInputModel.PlanItems)
                    and not nameof(ProductInputModel.PlanDetailsJson)
                    and not nameof(ProductInputModel.TaxId)
                    and not nameof(ProductInputModel.TaxType)
                    and not nameof(ProductInputModel.TaxRate))
                .ToList()
        };
    }

    /// <summary>Subscription lead limit for the company (same rule as the API). Null when a new lead is allowed.</summary>
    private async Task<string?> LeadLimitErrorAsync(int? adminId)
    {
        if (adminId is not > 0) return null;
        var (allowed, reason, _, _) = await new SubscriptionLimitService(_db).CanAddLeadAsync(adminId.Value);
        return allowed ? null : reason;
    }

    private IActionResult RedirectToReturnUrl(string? returnUrl, string fallbackAction)
    {
        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return Redirect(returnUrl);
        }
        return RedirectToAction(fallbackAction);
    }
}
