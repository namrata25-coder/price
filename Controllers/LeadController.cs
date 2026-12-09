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
    private readonly ISubscriptionLimitService _limitService;

    public LeadController(AppDbContext db, ISaaSPaymentService paymentService, ISubscriptionLimitService limitService)
    {
        _db = db;
        _paymentService = paymentService;
        _limitService = limitService;
    }

    // GET /Lead/Stats - Web endpoint returning LeadStatsResponseDto with tenant & role scoping
    [HttpGet]
    public async Task<IActionResult> Stats([FromQuery] LeadStatsRequest? filter)
    {
        var stats = await LeadStatsHelper.BuildStatsAsync(_db, User, filter);
        return Json(stats);
    }

    private void PopulateTenantQuotaInfo(UserRoleEntry? currentUser, int? overrideAdminId = null)
    {
        var effectiveAdminId = overrideAdminId ?? currentUser?.GetEffectiveAdminId();
        if (effectiveAdminId.HasValue && effectiveAdminId.Value > 0)
        {
            var sub = _db.CompanySubscriptions.FirstOrDefault(s => s.AdminId == effectiveAdminId.Value);
            var currentCount = _db.Leads.Count(l => l.AdminId == effectiveAdminId.Value);
            int maxLeads = sub?.MaxLeads > 0 ? sub.MaxLeads : 10;
            bool isExpired = sub != null && (DateTime.UtcNow > sub.EndDate || string.Equals(sub.Status, "Expired", StringComparison.OrdinalIgnoreCase));

            ViewBag.TenantSub = sub;
            ViewBag.CurrentLeadsCount = currentCount;
            ViewBag.MaxLeads = maxLeads;
            ViewBag.IsLimitReached = isExpired || (currentCount >= maxLeads);
            ViewBag.EffectiveAdminId = effectiveAdminId.Value;
            ViewBag.PlanName = sub?.PlanName ?? "Free Trial";
            ViewBag.AvailablePlans = _db.SubscriptionPlans.Where(p => p.IsActive).OrderBy(p => p.DisplayOrder).ToList();
        }
        else
        {
            ViewBag.IsLimitReached = false;
            ViewBag.MaxLeads = 10;
            ViewBag.CurrentLeadsCount = 0;
            ViewBag.AvailablePlans = _db.SubscriptionPlans.Where(p => p.IsActive).OrderBy(p => p.DisplayOrder).ToList();
        }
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
        PopulateTenantQuotaInfo(currentUser, effectiveAdminFilter);

        ViewData["Title"] = "Lead List";
        ViewData["ActivePage"] = "LeadList";
        ViewBag.SelectedAdminId = effectiveAdminFilter;

        return View(LeadDataScope.VisibleLeads(_db, User, effectiveAdminFilter).ToList());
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

        PopulateTenantQuotaInfo(currentUser);

        ViewData["Title"] = "Assigned Leads";
        ViewData["ActivePage"] = "AssignedList";

        var scoped = LeadDataScope.VisibleLeads(_db, User)
            .Where(l => !string.IsNullOrWhiteSpace(l.AssignedTo))
            .ToList();
        return View(scoped);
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
        return View(lead);
    }

    [HttpGet]
    public async Task<IActionResult> ProductCreate(int productId, CancellationToken cancellationToken)
    {
        var currentUser = PermissionChecker.GetCurrentUser(_db, User);
        if (!CanCreateLead(currentUser))
        {
            TempData["ErrorMessage"] = "Access Denied: You do not have permission to create leads.";
            return RedirectToAction(nameof(List));
        }

        var product = await ProductDataScope.Products(_db, currentUser)
            .AsNoTracking()
            .Include(item => item.Plans)
            .ThenInclude(plan => plan.Pricings)
            .AsSplitQuery()
            .FirstOrDefaultAsync(item => item.Id == productId, cancellationToken);
        if (product is null)
        {
            TempData["ErrorMessage"] = "Product not found or you do not have access to it.";
            return RedirectToAction("Index", "Product");
        }

        var input = new ProductLeadInputModel
        {
            ProductId = product.Id,
            Source = LookupData.Sources.FirstOrDefault() ?? "",
            LeadStatus = LookupData.Statuses.FirstOrDefault() ?? "",
            AssignedTo = LookupData.Employees.FirstOrDefault() ?? ""
        };
        var categories = await ProductLookupHelper.GetDynamicCategoriesAsync(_db, currentUser);
        var serviceTypes = await ProductLookupHelper.GetDynamicServiceTypesAsync(_db, currentUser);
        var taxes = await ProductLookupHelper.GetDynamicProductTaxesAsync(_db, currentUser);

        ViewData["Title"] = "Add Product Lead";
        ViewData["ActivePage"] = "LeadList";
        return View(new ProductLeadFormViewModel
        {
            Input = input,
            Product = product,
            ProductFields = ProductLeadDetailsBuilder.BuildFormFields(product, categories, serviceTypes, taxes)
        });
    }

    private bool CanCreateLead(UserRoleEntry? currentUser) =>
        PermissionChecker.IsAdmin(User, currentUser) ||
        PermissionChecker.IsSuperAdmin(User, currentUser) ||
        PermissionChecker.HasModulePermission(_db, currentUser, "Lead List", "Create") ||
        PermissionChecker.HasModulePermission(_db, currentUser, "Assigned Leads", "Create");

    /// <summary>
    /// Handles both Add (empty LeadId) and Edit/Reassign (existing LeadId) from the
    /// shared lead modal. Shared by both the Lead List and Assigned List pages, which
    /// each pass their own URL back in returnUrl so the user lands back where they were.
    /// </summary>
    [HttpPost]
    public IActionResult Save(LeadInputModel Input, string? returnUrl)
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

        if (string.IsNullOrWhiteSpace(Input.LeadId))
        {
            if (string.IsNullOrWhiteSpace(Input.AssignedTo))
                Input.AssignedTo = currentUser?.Name ?? User.Identity?.Name ?? "";
            var effectiveAdminId = currentUser?.GetEffectiveAdminId();
            if (effectiveAdminId.HasValue && effectiveAdminId.Value > 0)
            {
                var (allowed, reason, cur, max) = _limitService.CanAddLeadAsync(effectiveAdminId.Value).GetAwaiter().GetResult();
                if (!allowed)
                {
                    TempData["ErrorMessage"] = reason;
                    return RedirectToReturnUrl(returnUrl, "List");
                }
            }

            var lead = Input.ToLead();
            lead.AdminId = effectiveAdminId;
            lead.AdminCode = currentUser?.AdminCode;
            LeadStore.AddLead(lead);
            TempData["SuccessMessage"] = "Lead created successfully.";
        }
        else
        {
            var existing = LeadDataScope.GetVisibleLead(_db, User, Input.LeadId);
            if (existing is null)
            {
                TempData["ErrorMessage"] = "Lead not found or access denied.";
                return RedirectToReturnUrl(returnUrl, "List");
            }
            if (string.IsNullOrWhiteSpace(Input.AssignedTo))
                Input.AssignedTo = existing.AssignedTo;
            LeadStore.UpdateLead(Input.ToLead());
            TempData["SuccessMessage"] = "Lead updated successfully.";
        }

        return RedirectToReturnUrl(returnUrl, "List");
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
    public IActionResult Delete(string id, string? returnUrl)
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
        string? title, string? description, string? priority, string? expectedDate, string? budget, string? status, IFormFile? image,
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
                ImagePath = imagePath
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
    [HttpPost]
    public async Task<IActionResult> SaveEstimation(string leadId, string? number, string? date, string? projectRequirement,
        List<string>? itemName, List<string>? itemQty, List<string>? itemRate,
        string? discount, string? tax, string? validUntil, string? terms, string? notes, string? status, IFormFile? attachment,
        string? taxRate, string? taxName, string? taxType)
    {
        var lead = LeadDataScope.GetVisibleLead(_db, User, leadId);
        if (lead is null) return RedirectToAction("List");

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
        string? taxRate, string? taxName, string? taxType)
    {
        var lead = LeadDataScope.GetVisibleLead(_db, User, leadId);
        if (lead is null) return RedirectToAction("List");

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
        string? taxRate, string? taxName, string? taxType)
    {
        var lead = LeadDataScope.GetVisibleLead(_db, User, leadId);
        if (lead is null) return RedirectToAction("List");

        var existing = string.IsNullOrWhiteSpace(number) ? null : lead.Proposals.FirstOrDefault(p => p.Number == number);
        var entry = existing ?? new ProposalEntry { Number = LeadStore.NextProposalNumber() };

        var (attPath, attName, attError) = await FinanceAttachmentService.SaveAsync(attachment, "proposals");
        if (attError is not null)
        {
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

    private IActionResult RedirectToReturnUrl(string? returnUrl, string fallbackAction)
    {
        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return Redirect(returnUrl);
        }
        return RedirectToAction(fallbackAction);
    }
}
