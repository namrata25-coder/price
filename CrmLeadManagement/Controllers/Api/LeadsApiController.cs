using CrmLeadManagement.Models;
using CrmLeadManagement.Models.Dtos;
using CrmLeadManagement.Security;
using CrmLeadManagement.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CrmLeadManagement.Controllers.Api;

/// <summary>
/// JSON REST API for leads, backed by the same in-memory LeadStore used by the MVC views.
/// Base route: /api/leads
/// </summary>
[ApiController]
[Route("api/leads")]
[Produces("application/json")]
[Authorize(AuthenticationSchemes = CookieAuthenticationDefaults.AuthenticationScheme + "," + BearerTokenAuthenticationHandler.SchemeName)]
public class LeadsApiController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ILogger<LeadsApiController> _logger;
    private readonly IFileStorage _fileStorage;

    public LeadsApiController(AppDbContext db, ILogger<LeadsApiController> logger, IFileStorage fileStorage)
    {
        _db = db;
        _logger = logger;
        _fileStorage = fileStorage;
    }

    /// <summary>
    /// Saves pending changes right here, inside the action, before we return any result.
    /// This is what actually fixes the "200 OK then ERR_INCOMPLETE_CHUNKED_ENCODING" symptom:
    /// previously SaveChangesAsync() only ran in a trailing middleware in Program.cs, i.e.
    /// *after* this action had already returned Ok(...) and MVC had started writing the 200
    /// response to the client. If the save failed at that point it was too late to send a
    /// proper error — the connection was simply aborted mid-stream. Saving here means a DB
    /// failure is caught before any response is written, so the caller gets a clean 500 with
    /// a complete JSON body instead of a truncated chunked response.
    /// </summary>
    private Lead? GetVisibleLead(string id) => LeadDataScope.GetVisibleLead(_db, User, id);

    private IEnumerable<Lead> VisibleLeads() => LeadDataScope.VisibleLeads(_db, User);

    private async Task<bool> TrySaveAsync(string action)
    {
        try
        {
            await _db.SaveChangesAsync();
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to save changes while performing '{Action}'.", action);
            return false;
        }
    }

    // GET /api/leads
    // GET /api/leads?status=Qualified&assignedTo=Ananya+Sharma&search=orion
    [HttpGet]
    public ActionResult<IEnumerable<Lead>> GetAll([FromQuery] string? status, [FromQuery] string? assignedTo, [FromQuery] string? search)
    {
        var leads = VisibleLeads();

        if (!string.IsNullOrWhiteSpace(status))
            leads = leads.Where(l => string.Equals(l.LeadStatus, status, StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(assignedTo))
            leads = leads.Where(l => string.Equals(l.AssignedTo, assignedTo, StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            leads = leads.Where(l =>
                (!string.IsNullOrEmpty(l.LeadName) && l.LeadName.Contains(term, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrEmpty(l.CompanyName) && l.CompanyName.Contains(term, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrEmpty(l.MobileNumber) && l.MobileNumber.Contains(term, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrEmpty(l.Email) && l.Email.Contains(term, StringComparison.OrdinalIgnoreCase)));
        }

        return Ok(leads.ToList());
    }

    // GET /api/leads/assigned  (all leads that currently have an AssignedTo value)
    [HttpGet("assigned")]
    public ActionResult<IEnumerable<Lead>> GetAssigned()
    {
        return Ok(VisibleLeads().Where(l => !string.IsNullOrWhiteSpace(l.AssignedTo)).ToList());
    }

    // GET /api/leads/count
    // GET /api/leads/counts
    [HttpGet("count")]
    [HttpGet("counts")]
    public ActionResult<LeadCountSummaryDto> GetCount([FromQuery] string? assignedTo)
    {
        var leads = VisibleLeads();
        if (!string.IsNullOrWhiteSpace(assignedTo))
        {
            leads = leads.Where(l => string.Equals(l.AssignedTo, assignedTo, StringComparison.OrdinalIgnoreCase));
        }

        var list = leads.ToList();
        var total = list.Count;
        var assigned = list.Count(l => !string.IsNullOrWhiteSpace(l.AssignedTo));
        var unassigned = total - assigned;

        var byStatus = list
            .Where(l => !string.IsNullOrWhiteSpace(l.LeadStatus))
            .GroupBy(l => l.LeadStatus!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count());

        var byPriority = list
            .Where(l => !string.IsNullOrWhiteSpace(l.Priority))
            .GroupBy(l => l.Priority!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count());

        return Ok(new LeadCountSummaryDto
        {
            Total = total,
            Assigned = assigned,
            Unassigned = unassigned,
            ByStatus = byStatus,
            ByPriority = byPriority
        });
    }

    /// <summary>
    /// GET /api/leads/stats
    /// Returns aggregated lead details, portfolio counts (product, service, industry),
    /// employee counts, sales executive targets, and permanent employee salary details.
    /// </summary>
    [HttpGet("stats")]
    public async Task<ActionResult<LeadStatsResponseDto>> GetStats([FromQuery] LeadStatsRequest? filter)
    {
        var stats = await LeadStatsHelper.BuildStatsAsync(_db, User, filter);
        return Ok(stats);
    }

    /// <summary>
    /// POST /api/leads/stats
    /// Accepts an optional JSON filter body to retrieve aggregated lead, portfolio,
    /// employee count, sales executive target, and permanent employee salary stats.
    /// </summary>
    [HttpPost("stats")]
    public async Task<ActionResult<LeadStatsResponseDto>> PostStats([FromBody] LeadStatsRequest? filter)
    {
        var stats = await LeadStatsHelper.BuildStatsAsync(_db, User, filter);
        return Ok(stats);
    }

    // ===================== COMPANY CATEGORY / SUB-CATEGORY =====================

    // GET /api/leads/company-categories
    // Returns every company category with its sub-categories (for the Add Lead form dropdowns).
    [HttpGet("company-categories")]
    public IActionResult GetCompanyCategories()
    {
        var currentUser = PermissionChecker.GetCurrentUser(_db, User);
        var map = CompanyCategoryService.GetMap(_db, User, currentUser);
        return Ok(map.Select(kv => new { category = kv.Key, subCategories = kv.Value }).ToList());
    }

    // GET /api/leads/company-subcategories?category=Restaurant
    [HttpGet("company-subcategories")]
    public IActionResult GetCompanySubCategories([FromQuery] string? category)
    {
        if (string.IsNullOrWhiteSpace(category))
            return BadRequest(new ApiError { Message = "category query parameter is required." });

        var currentUser = PermissionChecker.GetCurrentUser(_db, User);
        var subs = CompanyCategoryService.GetSubCategories(_db, User, currentUser, category);
        return Ok(new { category = category.Trim(), subCategories = subs });
    }

    // POST /api/leads/company-subcategories   body: { "categoryName": "...", "subCategoryName": "..." }
    [HttpPost("company-subcategories")]
    [Consumes("application/json")]
    public async Task<IActionResult> AddCompanySubCategory([FromBody] CrmLeadManagement.Models.Dtos.App.AddCompanySubCategoryRequest request)
    {
        var currentUser = PermissionChecker.GetCurrentUser(_db, User);
        var (error, subName, subs) = await CompanyCategoryService.AddSubCategoryAsync(
            _db, User, currentUser, request?.CategoryName, request?.SubCategoryName);
        if (error is not null)
            return BadRequest(new ApiError { Message = error });

        return Ok(new
        {
            success = true,
            message = "Sub-category saved successfully",
            categoryName = (request?.CategoryName ?? "").Trim(),
            subCategoryName = subName,
            subCategories = subs
        });
    }

    // GET /api/leads/{id}
    [HttpGet("{id}")]
    public ActionResult<Lead> GetById(string id)
    {
        var lead = GetVisibleLead(id);
        if (lead is null) return NotFound(new ApiError { Message = $"Lead '{id}' not found." });
        return Ok(lead);
    }

    /// <summary>Returns product leads visible to the authenticated user.</summary>
    [HttpGet("product")]
    public async Task<ActionResult<IEnumerable<Lead>>> GetProductLeads(CancellationToken cancellationToken)
    {
        var leads = await LeadDataScope.ScopedLeadsQuery(_db, User)
            .Where(lead => lead.ProductId.HasValue)
            .ToListAsync(cancellationToken);
        return Ok(leads);
    }

    /// <summary>Returns the complete lead and saved product snapshot for a product lead.</summary>
    [HttpGet("product/{id}")]
    public async Task<ActionResult<Lead>> GetProductLeadById(string id, CancellationToken cancellationToken)
    {
        var lead = await LeadDataScope.ScopedLeadsQuery(_db, User)
            .FirstOrDefaultAsync(
                item => item.LeadId == id && item.ProductId.HasValue,
                cancellationToken);
        if (lead is null)
            return NotFound(new ApiError { Message = $"Product lead '{id}' not found." });
        return Ok(lead);
    }

    /// <summary>Creates a product lead using a product visible to the authenticated user.</summary>
    [HttpPost("product")]
    [Consumes("application/json")]
    public Task<ActionResult<Lead>> CreateProductLead(
        [FromBody] ProductLeadInputModel input,
        CancellationToken cancellationToken) =>
        CreateProductLeadCoreAsync(input, null, cancellationToken);

    [HttpPost("product")]
    [Consumes("multipart/form-data")]
    public Task<ActionResult<Lead>> CreateProductLeadForm(
        [FromForm] ProductLeadInputModel input,
        [FromForm] IFormFile? image,
        [FromForm] List<IFormFile>? images,
        CancellationToken cancellationToken) =>
        CreateProductLeadCoreAsync(input, CollectUploadedFiles(image, images), cancellationToken);

    private async Task<ActionResult<Lead>> CreateProductLeadCoreAsync(
        ProductLeadInputModel input,
        List<IFormFile>? uploadedFiles,
        CancellationToken cancellationToken)
    {
        if (input.ProductId <= 0 || string.IsNullOrWhiteSpace(input.LeadName))
            return BadRequest(new ApiError { Message = "ProductId and LeadName are required." });

        var currentUser = PermissionChecker.GetCurrentUser(_db, User);
        if (uploadedFiles is { Count: > 0 })
        {
            if (!CanModifyLeadImages(currentUser))
                return StatusCode(StatusCodes.Status403Forbidden, new ApiError { Message = "You do not have permission to upload images for this lead." });
            var imgError = ValidateLeadImageFiles(0, uploadedFiles);
            if (imgError != null) return BadRequest(new ApiError { Message = imgError });
        }

        var product = await FindVisibleProductAsync(input.ProductId, currentUser, cancellationToken);
        if (product is null)
            return NotFound(new ApiError { Message = $"Product '{input.ProductId}' not found." });
        if (!TryResolveProductLeadPricing(product, input, out var planIndex, out var pricingIndex))
            return BadRequest(new ApiError { Message = "Select a valid product plan and duration." });
        if (!await TryResolveProductLeadOptionsAsync(product, input, currentUser))
            return BadRequest(new ApiError { Message = "Select a valid product category and service type." });

        var effectiveAdminId = currentUser?.GetEffectiveAdminId();

        var lead = input.ToLead();
        lead.LeadId = "";
        lead.Location = string.Join(", ", new[] { input.Address, input.City, input.State, input.Country }
            .Where(value => !string.IsNullOrWhiteSpace(value)));
        lead.ProductId = product.Id;
        lead.ProductDetailsJson = ProductLeadDetailsBuilder.CreateSnapshot(
            product,
            planIndex,
            pricingIndex,
            input.ProductCategory,
            input.ProductServiceType);
        lead.AdminId = effectiveAdminId;
        lead.AdminCode = currentUser?.AdminCode;
        if (await LeadLimitResultAsync(lead.AdminId) is { } productLimitResult) return productLimitResult;
        lead = LeadStore.AddLead(lead);
        if (uploadedFiles is { Count: > 0 })
            await SaveLeadImagesAsync(lead, uploadedFiles, currentUser, null, cancellationToken);
        return CreatedAtAction(nameof(GetProductLeadById), new { id = lead.LeadId }, lead);
    }

    /// <summary>Updates a product lead and refreshes its snapshot from an accessible product.</summary>
    [HttpPut("product/{id}")]
    [Consumes("application/json")]
    public Task<ActionResult<Lead>> UpdateProductLead(
        string id,
        [FromBody] ProductLeadInputModel input,
        CancellationToken cancellationToken) =>
        UpdateProductLeadCoreAsync(id, input, null, false, cancellationToken);

    [HttpPut("product/{id}")]
    [Consumes("multipart/form-data")]
    public Task<ActionResult<Lead>> UpdateProductLeadForm(
        string id,
        [FromForm] ProductLeadInputModel input,
        [FromForm] IFormFile? image,
        [FromForm] List<IFormFile>? images,
        [FromForm] bool removeImage = false,
        CancellationToken cancellationToken = default) =>
        UpdateProductLeadCoreAsync(id, input, CollectUploadedFiles(image, images), removeImage, cancellationToken);

    private async Task<ActionResult<Lead>> UpdateProductLeadCoreAsync(
        string id,
        ProductLeadInputModel input,
        List<IFormFile>? uploadedFiles,
        bool removeImage,
        CancellationToken cancellationToken)
    {
        var existing = await LeadDataScope.ScopedLeadsQuery(_db, User)
            .FirstOrDefaultAsync(
                lead => lead.LeadId == id && lead.ProductId.HasValue,
                cancellationToken);
        if (existing is null)
            return NotFound(new ApiError { Message = $"Product lead '{id}' not found." });
        if (input.ProductId <= 0 || string.IsNullOrWhiteSpace(input.LeadName))
            return BadRequest(new ApiError { Message = "ProductId and LeadName are required." });

        var currentUser = PermissionChecker.GetCurrentUser(_db, User);
        if ((removeImage || uploadedFiles is { Count: > 0 }) && !CanModifyLeadImages(currentUser))
            return StatusCode(StatusCodes.Status403Forbidden, new ApiError { Message = "You do not have permission to modify images for this lead." });
        if (uploadedFiles is { Count: > 0 })
        {
            var remainingCount = removeImage ? 0 : existing.Images.Count;
            var imgError = ValidateLeadImageFiles(remainingCount, uploadedFiles);
            if (imgError != null) return BadRequest(new ApiError { Message = imgError });
        }

        var product = await FindVisibleProductAsync(input.ProductId, currentUser, cancellationToken);
        if (product is null)
            return NotFound(new ApiError { Message = $"Product '{input.ProductId}' not found." });
        if (!TryResolveProductLeadPricing(product, input, out var planIndex, out var pricingIndex))
            return BadRequest(new ApiError { Message = "Select a valid product plan and duration." });
        if (!await TryResolveProductLeadOptionsAsync(product, input, currentUser))
            return BadRequest(new ApiError { Message = "Select a valid product category and service type." });

        input.LeadId = id;
        var updated = input.ToLead();
        updated.Location = string.Join(", ", new[] { input.Address, input.City, input.State, input.Country }
            .Where(value => !string.IsNullOrWhiteSpace(value)));
        LeadStore.ApplyUpdate(existing, updated);

        existing.ProductId = product.Id;
        existing.ProductDetailsJson = ProductLeadDetailsBuilder.CreateSnapshot(
            product,
            planIndex,
            pricingIndex,
            input.ProductCategory,
            input.ProductServiceType);
        await ApplyLeadImageUpdateAsync(existing, uploadedFiles, removeImage, currentUser, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        return Ok(existing);
    }

    /// <summary>Deletes a product lead without affecting the associated product.</summary>
    [HttpDelete("product/{id}")]
    public async Task<IActionResult> DeleteProductLead(string id, CancellationToken cancellationToken)
    {
        var lead = await LeadDataScope.ScopedLeadsQuery(_db, User)
            .FirstOrDefaultAsync(
                item => item.LeadId == id && item.ProductId.HasValue,
                cancellationToken);
        if (lead is null)
            return NotFound(new ApiError { Message = $"Product lead '{id}' not found." });

        _db.Leads.Remove(lead);
        await _db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    /// <summary>Returns service leads visible to the authenticated user.</summary>
    [HttpGet("service")]
    public async Task<ActionResult<IEnumerable<Lead>>> GetServiceLeads(CancellationToken cancellationToken)
    {
        var leads = await LeadDataScope.ScopedLeadsQuery(_db, User)
            .Where(lead => lead.ServiceId.HasValue)
            .ToListAsync(cancellationToken);
        return Ok(leads);
    }

    /// <summary>Returns the complete lead and saved service snapshot for a service lead.</summary>
    [HttpGet("service/{id}")]
    public async Task<ActionResult<Lead>> GetServiceLeadById(string id, CancellationToken cancellationToken)
    {
        var lead = await LeadDataScope.ScopedLeadsQuery(_db, User)
            .FirstOrDefaultAsync(
                item => item.LeadId == id && item.ServiceId.HasValue,
                cancellationToken);
        if (lead is null)
            return NotFound(new ApiError { Message = $"Service lead '{id}' not found." });
        return Ok(lead);
    }

    /// <summary>Creates a service lead from a service visible to the authenticated user.</summary>
    [HttpPost("service")]
    [Consumes("application/json")]
    public Task<ActionResult<Lead>> CreateServiceLead(
        [FromBody] ServiceLeadInputModel input,
        CancellationToken cancellationToken) =>
        CreateServiceLeadCoreAsync(input, null, cancellationToken);

    [HttpPost("service")]
    [Consumes("multipart/form-data")]
    public Task<ActionResult<Lead>> CreateServiceLeadForm(
        [FromForm] ServiceLeadInputModel input,
        [FromForm] IFormFile? image,
        [FromForm] List<IFormFile>? images,
        CancellationToken cancellationToken) =>
        CreateServiceLeadCoreAsync(input, CollectUploadedFiles(image, images), cancellationToken);

    private async Task<ActionResult<Lead>> CreateServiceLeadCoreAsync(
        ServiceLeadInputModel input,
        List<IFormFile>? uploadedFiles,
        CancellationToken cancellationToken)
    {
        if (input.ServiceId <= 0 ||
            string.IsNullOrWhiteSpace(input.LeadName) ||
            string.IsNullOrWhiteSpace(input.CompanyName) ||
            string.IsNullOrWhiteSpace(input.MobileNumber) ||
            string.IsNullOrWhiteSpace(input.Email))
        {
            return BadRequest(new ApiError { Message = "ServiceId, LeadName, CompanyName, MobileNumber and Email are required." });
        }

        var currentUser = PermissionChecker.GetCurrentUser(_db, User);
        if (uploadedFiles is { Count: > 0 })
        {
            if (!CanModifyLeadImages(currentUser))
                return StatusCode(StatusCodes.Status403Forbidden, new ApiError { Message = "You do not have permission to upload images for this lead." });
            var imgError = ValidateLeadImageFiles(0, uploadedFiles);
            if (imgError != null) return BadRequest(new ApiError { Message = imgError });
        }

        var service = await FindVisibleServiceAsync(input.ServiceId, currentUser, cancellationToken);
        if (service is null)
            return NotFound(new ApiError { Message = $"Service '{input.ServiceId}' not found." });

        var options = await LoadServiceLeadOptionsAsync(currentUser, cancellationToken);
        var selectionErrors = ServiceLeadDetailsBuilder.ValidateSelections(input, service, options);
        if (selectionErrors.Count > 0)
            return BadRequest(new ApiError { Message = selectionErrors[0].Message });

        var taxes = await ProductLookupHelper.GetDynamicProductTaxesAsync(_db, currentUser);
        TaxMaster? selectedTax = null;
        var selectedTaxId = input.TaxId.GetValueOrDefault();
        if (selectedTaxId > 0)
        {
            selectedTax = taxes.FirstOrDefault(tax => tax.Id == selectedTaxId);
            if (selectedTax is null)
                return BadRequest(new ApiError { Message = "Select an active tax available to your company." });
        }

        input.LeadId = "";
        if (string.IsNullOrWhiteSpace(input.AssignedTo))
            input.AssignedTo = currentUser?.Name ?? User.Identity?.Name ?? "";
        var lead = input.ToLead();
        lead.Location = string.Join(", ", new[] { input.Address, input.City, input.State, input.Country }
            .Where(value => !string.IsNullOrWhiteSpace(value)));
        lead.ProductId = null;
        lead.ProductDetailsJson = null;
        lead.ServiceId = service.Id;
        lead.ServiceDetailsJson = ServiceLeadDetailsBuilder.CreateSnapshot(service, input, selectedTax);
        lead.AdminId = currentUser?.GetEffectiveAdminId();
        lead.AdminCode = currentUser?.AdminCode;
        if (await LeadLimitResultAsync(lead.AdminId) is { } serviceLimitResult) return serviceLimitResult;
        lead = LeadStore.AddLead(lead);
        if (uploadedFiles is { Count: > 0 })
            await SaveLeadImagesAsync(lead, uploadedFiles, currentUser, null, cancellationToken);
        return CreatedAtAction(nameof(GetServiceLeadById), new { id = lead.LeadId }, lead);
    }

    /// <summary>Updates the lead details and service snapshot while preserving the original service association.</summary>
    [HttpPut("service/{id}")]
    [Consumes("application/json")]
    public Task<ActionResult<Lead>> UpdateServiceLead(
        string id,
        [FromBody] ServiceLeadInputModel input,
        CancellationToken cancellationToken) =>
        UpdateServiceLeadCoreAsync(id, input, null, false, cancellationToken);

    [HttpPut("service/{id}")]
    [Consumes("multipart/form-data")]
    public Task<ActionResult<Lead>> UpdateServiceLeadForm(
        string id,
        [FromForm] ServiceLeadInputModel input,
        [FromForm] IFormFile? image,
        [FromForm] List<IFormFile>? images,
        [FromForm] bool removeImage = false,
        CancellationToken cancellationToken = default) =>
        UpdateServiceLeadCoreAsync(id, input, CollectUploadedFiles(image, images), removeImage, cancellationToken);

    private async Task<ActionResult<Lead>> UpdateServiceLeadCoreAsync(
        string id,
        ServiceLeadInputModel input,
        List<IFormFile>? uploadedFiles,
        bool removeImage,
        CancellationToken cancellationToken)
    {
        var existing = await LeadDataScope.ScopedLeadsQuery(_db, User)
            .FirstOrDefaultAsync(
                lead => lead.LeadId == id && lead.ServiceId.HasValue,
                cancellationToken);
        if (existing is null)
            return NotFound(new ApiError { Message = $"Service lead '{id}' not found." });
        if (string.IsNullOrWhiteSpace(input.LeadName) ||
            string.IsNullOrWhiteSpace(input.CompanyName) ||
            string.IsNullOrWhiteSpace(input.MobileNumber) ||
            string.IsNullOrWhiteSpace(input.Email))
        {
            return BadRequest(new ApiError { Message = "LeadName, CompanyName, MobileNumber and Email are required." });
        }

        var currentUser = PermissionChecker.GetCurrentUser(_db, User);
        if ((removeImage || uploadedFiles is { Count: > 0 }) && !CanModifyLeadImages(currentUser))
            return StatusCode(StatusCodes.Status403Forbidden, new ApiError { Message = "You do not have permission to modify images for this lead." });
        if (uploadedFiles is { Count: > 0 })
        {
            var remainingCount = removeImage ? 0 : existing.Images.Count;
            var imgError = ValidateLeadImageFiles(remainingCount, uploadedFiles);
            if (imgError != null) return BadRequest(new ApiError { Message = imgError });
        }

        var serviceId = existing.ServiceId!.Value;
        var service = await FindVisibleServiceAsync(serviceId, currentUser, cancellationToken);
        if (service is null)
            return NotFound(new ApiError { Message = $"Service '{serviceId}' not found." });

        var options = await LoadServiceLeadOptionsAsync(currentUser, cancellationToken);
        var selectionErrors = ServiceLeadDetailsBuilder.ValidateSelections(input, service, options);
        if (selectionErrors.Count > 0)
            return BadRequest(new ApiError { Message = selectionErrors[0].Message });

        var taxes = await ProductLookupHelper.GetDynamicProductTaxesAsync(_db, currentUser);
        TaxMaster? selectedTax = null;
        var selectedTaxId = input.TaxId.GetValueOrDefault();
        if (selectedTaxId > 0)
        {
            selectedTax = taxes.FirstOrDefault(tax => tax.Id == selectedTaxId);
            if (selectedTax is null)
                return BadRequest(new ApiError { Message = "Select an active tax available to your company." });
        }

        input.LeadId = id;
        var updated = input.ToLead();
        updated.Location = string.Join(", ", new[] { input.Address, input.City, input.State, input.Country }
            .Where(value => !string.IsNullOrWhiteSpace(value)));
        LeadStore.ApplyUpdate(existing, updated);
        existing.ProductId = null;
        existing.ProductDetailsJson = null;
        existing.ServiceId = service.Id;
        existing.ServiceDetailsJson = ServiceLeadDetailsBuilder.CreateSnapshot(service, input, selectedTax);
        await ApplyLeadImageUpdateAsync(existing, uploadedFiles, removeImage, currentUser, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        return Ok(existing);
    }

    /// <summary>Deletes a service lead without affecting the associated service.</summary>
    [HttpDelete("service/{id}")]
    public async Task<IActionResult> DeleteServiceLead(string id, CancellationToken cancellationToken)
    {
        var lead = await LeadDataScope.ScopedLeadsQuery(_db, User)
            .FirstOrDefaultAsync(
                item => item.LeadId == id && item.ServiceId.HasValue,
                cancellationToken);
        if (lead is null)
            return NotFound(new ApiError { Message = $"Service lead '{id}' not found." });

        _db.Leads.Remove(lead);
        await _db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    private Task<Product?> FindVisibleProductAsync(
        int productId,
        UserRoleEntry? currentUser,
        CancellationToken cancellationToken) =>
        ProductDataScope.Products(_db, currentUser)
            .Include(product => product.Plans)
            .ThenInclude(plan => plan.Pricings)
            .AsSplitQuery()
            .FirstOrDefaultAsync(product => product.Id == productId, cancellationToken);

    private Task<PortfolioService?> FindVisibleServiceAsync(
        int serviceId,
        UserRoleEntry? currentUser,
        CancellationToken cancellationToken) =>
        ProductDataScope.Services(_db, currentUser)
            .AsNoTracking()
            .FirstOrDefaultAsync(service => service.Id == serviceId, cancellationToken);

    private async Task<Dictionary<string, List<ServiceOption>>> LoadServiceLeadOptionsAsync(
        UserRoleEntry? currentUser,
        CancellationToken cancellationToken)
    {
        var options = await ProductDataScope.ServiceOptions(_db, currentUser)
            .AsNoTracking()
            .OrderBy(option => option.SortOrder)
            .ThenBy(option => option.Value)
            .ToListAsync(cancellationToken);
        return options
            .GroupBy(option => option.Category)
            .ToDictionary(group => group.Key, group => group.ToList());
    }

    private static bool TryResolveProductLeadPricing(
        Product product,
        ProductLeadInputModel input,
        out int? planIndex,
        out int? pricingIndex)
    {
        planIndex = input.ProductPlanIndex;
        pricingIndex = input.ProductPricingIndex;

        if (!planIndex.HasValue && !pricingIndex.HasValue)
        {
            var defaultSelection = ProductLeadDetailsBuilder.GetDefaultPricingSelection(product);
            if (!defaultSelection.HasValue)
                return false;

            planIndex = defaultSelection.Value.PlanIndex;
            pricingIndex = defaultSelection.Value.PricingIndex;
        }

        return ProductLeadDetailsBuilder.TryGetPricingSelection(
            product,
            planIndex,
            pricingIndex,
            out _,
            out _);
    }

    private async Task<bool> TryResolveProductLeadOptionsAsync(
        Product product,
        ProductLeadInputModel input,
        UserRoleEntry? currentUser)
    {
        input.ProductCategory ??= product.Category;
        input.ProductServiceType ??= product.ServiceType;

        var categories = await ProductLookupHelper.GetDynamicCategoriesAsync(_db, currentUser);
        var serviceTypes = await ProductLookupHelper.GetDynamicServiceTypesAsync(_db, currentUser);
        return ProductLeadDetailsBuilder.IsOptionAllowed(
                   input.ProductCategory,
                   product.Category,
                   categories) &&
               ProductLeadDetailsBuilder.IsOptionAllowed(
                   input.ProductServiceType,
                   product.ServiceType,
                   serviceTypes,
                   allowEmpty: true);
    }

    // POST /api/leads
    [HttpPost]
    [Consumes("application/json")]
    public Task<ActionResult<Lead>> Create(
        [FromBody] LeadInputModel input,
        [FromServices] ISubscriptionLimitService limitService,
        CancellationToken cancellationToken) =>
        CreateCoreAsync(input, null, limitService, cancellationToken);

    [HttpPost]
    [Consumes("multipart/form-data")]
    public Task<ActionResult<Lead>> CreateForm(
        [FromForm] LeadInputModel input,
        [FromForm] IFormFile? image,
        [FromForm] List<IFormFile>? images,
        [FromServices] ISubscriptionLimitService limitService,
        CancellationToken cancellationToken) =>
        CreateCoreAsync(input, CollectUploadedFiles(image, images), limitService, cancellationToken);

    private async Task<ActionResult<Lead>> CreateCoreAsync(
        LeadInputModel input,
        List<IFormFile>? uploadedFiles,
        ISubscriptionLimitService limitService,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(input.LeadName))
            return BadRequest(new ApiError { Message = "LeadName is required." });

        var authEmail = User.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value;
        var currentUser = _db.Users.FirstOrDefault(u => u.Email == authEmail);
        var isAdmin = User.IsInRole("Admin") ||
            (currentUser is not null && string.Equals(currentUser.Role, "Admin", StringComparison.OrdinalIgnoreCase));
        if (!isAdmin &&
            !PermissionChecker.HasModulePermission(_db, currentUser, "Lead List", "Create") &&
            !PermissionChecker.HasModulePermission(_db, currentUser, "Assigned Leads", "Create"))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ApiError { Message = "You do not have permission to create leads." });
        }

        if (uploadedFiles is { Count: > 0 })
        {
            if (!CanModifyLeadImages(currentUser))
                return StatusCode(StatusCodes.Status403Forbidden, new ApiError { Message = "You do not have permission to upload images for this lead." });
            var imgError = ValidateLeadImageFiles(0, uploadedFiles);
            if (imgError != null) return BadRequest(new ApiError { Message = imgError });
        }

        var effectiveAdminId = currentUser?.GetEffectiveAdminId();
        if (effectiveAdminId is > 0)
        {
            var (allowed, reason, current, maximum) = await limitService.CanAddLeadAsync(effectiveAdminId.Value);
            if (!allowed)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new
                {
                    message = reason,
                    current,
                    max = maximum
                });
            }
        }

        // Ignore any client-supplied LeadId on create; the store always assigns the next id.
        input.LeadId = "";
        // Non-admin roles can only create leads assigned to themselves.
        if (!PermissionChecker.IsAdmin(User, currentUser))
            input.AssignedTo = currentUser?.Name ?? User.Identity?.Name ?? "";
        else if (string.IsNullOrWhiteSpace(input.AssignedTo))
            input.AssignedTo = currentUser?.Name ?? User.Identity?.Name ?? "";
        var lead = input.ToLead();
        lead.AdminId = effectiveAdminId;
        lead.AdminCode = currentUser?.AdminCode;
        lead = LeadStore.AddLead(lead);
        if (uploadedFiles is { Count: > 0 })
            await SaveLeadImagesAsync(lead, uploadedFiles, currentUser, null, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = lead.LeadId }, lead);
    }

    // PUT /api/leads/{id}
    [HttpPut("{id}")]
    [Consumes("application/json")]
    public Task<ActionResult<Lead>> Update(string id, [FromBody] LeadInputModel input, CancellationToken cancellationToken) =>
        UpdateCoreAsync(id, input, null, false, cancellationToken);

    [HttpPut("{id}")]
    [Consumes("multipart/form-data")]
    public Task<ActionResult<Lead>> UpdateForm(
        string id,
        [FromForm] LeadInputModel input,
        [FromForm] IFormFile? image,
        [FromForm] List<IFormFile>? images,
        [FromForm] bool removeImage = false,
        CancellationToken cancellationToken = default) =>
        UpdateCoreAsync(id, input, CollectUploadedFiles(image, images), removeImage, cancellationToken);

    private async Task<ActionResult<Lead>> UpdateCoreAsync(
        string id,
        LeadInputModel input,
        List<IFormFile>? uploadedFiles,
        bool removeImage,
        CancellationToken cancellationToken)
    {
        var existing = GetVisibleLead(id);
        if (existing is null)
            return NotFound(new ApiError { Message = $"Lead '{id}' not found." });

        var currentUser = PermissionChecker.GetCurrentUser(_db, User);
        if ((removeImage || uploadedFiles is { Count: > 0 }) && !CanModifyLeadImages(currentUser))
            return StatusCode(StatusCodes.Status403Forbidden, new ApiError { Message = "You do not have permission to modify images for this lead." });
        if (uploadedFiles is { Count: > 0 })
        {
            var remainingCount = removeImage ? 0 : existing.Images.Count;
            var imgError = ValidateLeadImageFiles(remainingCount, uploadedFiles);
            if (imgError != null) return BadRequest(new ApiError { Message = imgError });
        }

        input.LeadId = id;
        if (string.IsNullOrWhiteSpace(input.AssignedTo))
            input.AssignedTo = existing.AssignedTo;
        LeadStore.UpdateLead(input.ToLead());
        if (removeImage || uploadedFiles is { Count: > 0 })
        {
            await ApplyLeadImageUpdateAsync(existing, uploadedFiles, removeImage, currentUser, cancellationToken);
            await _db.SaveChangesAsync(cancellationToken);
        }
        return Ok(GetVisibleLead(id));
    }

    // DELETE /api/leads/{id}
    [HttpDelete("{id}")]
    public async Task<IActionResult> Delete(string id)
    {
        var existing = GetVisibleLead(id);
        if (existing is null)
            return NotFound(new ApiError { Message = $"Lead '{id}' not found." });

        foreach (var img in existing.Images.ToList())
            await _fileStorage.DeleteAsync(img.ImagePath);

        var removed = LeadStore.DeleteLead(id);
        if (!removed) return NotFound(new ApiError { Message = $"Lead '{id}' not found." });
        return NoContent();
    }

    // POST /api/leads/{id}/images
    [HttpPost("{id}/images")]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<Lead>> UploadImages(
        string id,
        [FromForm] LeadImagesUploadRequest request,
        CancellationToken cancellationToken)
    {
        var lead = await FindVisibleLeadAsync(id, cancellationToken);
        if (lead is null)
            return NotFound(new ApiError { Message = $"Lead '{id}' not found." });

        var currentUser = PermissionChecker.GetCurrentUser(_db, User);
        if (!CanModifyLeadImages(currentUser))
            return StatusCode(StatusCodes.Status403Forbidden, new ApiError { Message = "You do not have permission to upload images for this lead." });

        var files = request.Images?.Where(f => f is not null).ToList() ?? new List<IFormFile>();
        if (files.Count == 0)
            return BadRequest(new ApiError { Message = "At least one image file is required in 'images'." });

        var imgError = ValidateLeadImageFiles(lead.Images.Count, files);
        if (imgError != null)
            return BadRequest(new ApiError { Message = imgError });

        var caption = string.IsNullOrWhiteSpace(request.Caption) ? null : request.Caption.Trim();
        await SaveLeadImagesAsync(lead, files, currentUser, caption, cancellationToken);
        return Ok(lead);
    }

    private static List<IFormFile> CollectUploadedFiles(IFormFile? single, List<IFormFile>? multiple)
    {
        var list = new List<IFormFile>();
        if (single != null) list.Add(single);
        if (multiple != null)
        {
            foreach (var f in multiple)
            {
                if (f != null) list.Add(f);
            }
        }
        return list;
    }

    private static string? ValidateLeadImageFiles(int existingCount, IReadOnlyList<IFormFile> files)
    {
        const int maxImagesPerLead = 10;
        const long maxFileBytes = 5 * 1024 * 1024;
        var allowedExtensions = new[] { ".jpg", ".jpeg", ".png", ".webp" };

        if (existingCount + files.Count > maxImagesPerLead)
            return $"A lead can have at most {maxImagesPerLead} images (currently {existingCount}, attempted to add {files.Count}).";

        foreach (var file in files)
        {
            if (file.Length <= 0)
                return $"Image '{file.FileName}' is empty.";
            if (file.Length > maxFileBytes)
                return $"Image '{file.FileName}' exceeds the 5 MB limit.";
            var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (!allowedExtensions.Contains(ext))
                return $"Unsupported file type '{ext}' for '{file.FileName}'. Allowed: .jpg, .jpeg, .png, .webp.";
        }
        return null;
    }

    private async Task SaveLeadImagesAsync(
        Lead lead,
        IReadOnlyList<IFormFile> files,
        UserRoleEntry? currentUser,
        string? caption,
        CancellationToken cancellationToken)
    {
        var uploadedBy = currentUser?.Name ?? User.Identity?.Name ?? currentUser?.Email ?? "Unknown";
        var uploadedAt = DateTime.UtcNow.ToString("O");
        var effectiveAdminId = lead.AdminId ?? currentUser?.GetEffectiveAdminId();

        foreach (var file in files)
        {
            var imagePath = await _fileStorage.SaveAsync(file, "lead-images", cancellationToken);
            var entry = new LeadImage
            {
                LeadId = lead.Id,
                AdminId = effectiveAdminId,
                ImagePath = imagePath,
                FileName = Path.GetFileName(file.FileName),
                Caption = caption,
                UploadedBy = uploadedBy,
                UploadedAt = uploadedAt
            };
            lead.Images.Add(entry);
            _db.LeadImages.Add(entry);
        }

        await _db.SaveChangesAsync(cancellationToken);
    }

    private async Task ApplyLeadImageUpdateAsync(
        Lead existing,
        List<IFormFile>? uploadedFiles,
        bool removeImage,
        UserRoleEntry? currentUser,
        CancellationToken cancellationToken)
    {
        if (removeImage && existing.Images.Count > 0)
        {
            foreach (var img in existing.Images.ToList())
            {
                await _fileStorage.DeleteAsync(img.ImagePath, cancellationToken);
                _db.LeadImages.Remove(img);
            }
            existing.Images.Clear();
        }

        if (uploadedFiles is { Count: > 0 })
        {
            await SaveLeadImagesAsync(existing, uploadedFiles, currentUser, null, cancellationToken);
        }
    }

    // DELETE /api/leads/{id}/images/{imageId}
    [HttpDelete("{id}/images/{imageId:int}")]
    public async Task<ActionResult<Lead>> DeleteImage(
        string id,
        int imageId,
        CancellationToken cancellationToken)
    {
        var lead = await FindVisibleLeadAsync(id, cancellationToken);
        if (lead is null)
            return NotFound(new ApiError { Message = $"Lead '{id}' not found." });

        var currentUser = PermissionChecker.GetCurrentUser(_db, User);
        if (!CanModifyLeadImages(currentUser))
            return StatusCode(StatusCodes.Status403Forbidden, new ApiError { Message = "You do not have permission to delete images for this lead." });

        var image = lead.Images.FirstOrDefault(i => i.Id == imageId);
        if (image is null)
            return NotFound(new ApiError { Message = $"Image '{imageId}' not found on lead '{lead.LeadId}'." });

        await _fileStorage.DeleteAsync(image.ImagePath, cancellationToken);
        lead.Images.Remove(image);
        _db.LeadImages.Remove(image);
        await _db.SaveChangesAsync(cancellationToken);

        return Ok(lead);
    }

    private async Task<Lead?> FindVisibleLeadAsync(string id, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        var scoped = LeadDataScope.ScopedLeadsQuery(_db, User);
        if (int.TryParse(id, out var numId))
            return await scoped.FirstOrDefaultAsync(l => l.Id == numId || l.LeadId == id, cancellationToken);
        return await scoped.FirstOrDefaultAsync(l => l.LeadId == id, cancellationToken);
    }

    private bool CanModifyLeadImages(UserRoleEntry? currentUser)
    {
        if (PermissionChecker.IsAdmin(User, currentUser) || PermissionChecker.IsSuperAdmin(User, currentUser))
            return true;

        return PermissionChecker.HasModulePermission(_db, currentUser, "Lead List", "Edit") ||
               PermissionChecker.HasModulePermission(_db, currentUser, "Lead List", "Create") ||
               PermissionChecker.HasModulePermission(_db, currentUser, "Assigned Leads", "Edit") ||
               PermissionChecker.HasModulePermission(_db, currentUser, "Assigned Leads", "Create");
    }

    // POST /api/leads/{id}/calls
    // POST /api/leads/{id}/call-details
    [HttpPost("{id}/calls")]
    [HttpPost("{id}/call-details")]
    public async Task<IActionResult> AddCall(string id, [FromBody] AddCallRequest request)
    {
        var lead = GetVisibleLead(id);
        if (lead is null) return NotFound(new ApiError { Message = $"Lead '{id}' not found." });

        if (string.IsNullOrWhiteSpace(request.CallDate) || string.IsNullOrWhiteSpace(request.CallTime) || string.IsNullOrWhiteSpace(request.CallStatus))
            return BadRequest(new ApiError { Message = "CallDate, CallTime and CallStatus are required." });

        var remarkText = !string.IsNullOrWhiteSpace(request.Remark) 
            ? request.Remark 
            : (!string.IsNullOrWhiteSpace(request.Remarks) ? request.Remarks : (request.Notes ?? ""));

        var newCall = new CallHistoryEntry
        {
            CallDate = request.CallDate,
            CallTime = request.CallTime,
            CallType = string.IsNullOrWhiteSpace(request.CallType) ? "Outgoing" : request.CallType,
            CallStatus = request.CallStatus,
            Duration = request.Duration ?? "",
            Employee = lead.AssignedTo,
            Notes = remarkText
        };

        lead.CallHistory.Add(newCall);

        if (!await TrySaveAsync($"add call detail for lead '{id}'"))
        {
            return StatusCode(500, new ApiError { Message = "Failed to save call detail to database." });
        }

        return Ok(new
        {
            success = true,
            message = "Call detail saved successfully",
            leadId = lead.LeadId,
            call = newCall,
            lead = lead
        });
    }

    // POST /api/leads/{id}/followups
    [HttpPost("{id}/followups")]
    public async Task<IActionResult> AddFollowUp(string id, [FromBody] AddFollowUpRequest request)
    {
        var lead = GetVisibleLead(id);
        if (lead is null) return NotFound(new ApiError { Message = $"Lead '{id}' not found." });

        if (string.IsNullOrWhiteSpace(request.FollowUpDate) || string.IsNullOrWhiteSpace(request.FollowUpTime) || string.IsNullOrWhiteSpace(request.Status))
            return BadRequest(new ApiError { Message = "FollowUpDate, FollowUpTime and Status are required." });

        var newFollowUp = new FollowUpEntry
        {
            FollowUpDate = request.FollowUpDate,
            NextFollowUpDate = request.NextFollowUpDate ?? "",
            FollowUpTime = request.FollowUpTime,
            FollowUpType = string.IsNullOrWhiteSpace(request.FollowUpType) ? "Call" : request.FollowUpType,
            AssignedEmployee = lead.AssignedTo,
            Status = request.Status,
            Remarks = request.Remarks ?? ""
        };

        lead.FollowUps.Add(newFollowUp);

        // Keep the lead's "next follow-up" quick-glance field in sync with the latest entry.
        lead.FollowUpDate = request.NextFollowUpDate ?? request.FollowUpDate;

        if (!await TrySaveAsync($"add follow-up for lead '{id}'"))
        {
            return StatusCode(500, new ApiError { Message = "Failed to save follow-up to database." });
        }

        return Ok(new
        {
            success = true,
            message = "Follow-up saved successfully",
            leadId = lead.LeadId,
            followUp = newFollowUp,
            lead = lead
        });
    }

    // POST /api/leads/{id}/visits
    [HttpPost("{id}/visits")]
    public async Task<IActionResult> AddVisit(string id, [FromBody] AddVisitRequest request)
    {
        var lead = GetVisibleLead(id);
        if (lead is null) return NotFound(new ApiError { Message = $"Lead '{id}' not found." });

        if (string.IsNullOrWhiteSpace(request.VisitDate) || string.IsNullOrWhiteSpace(request.VisitTime) || string.IsNullOrWhiteSpace(request.VisitLocation))
            return BadRequest(new ApiError { Message = "VisitDate, VisitTime and VisitLocation are required." });

        var newVisit = new VisitEntry
        {
            VisitDate = request.VisitDate,
            VisitTime = request.VisitTime,
            VisitLocation = request.VisitLocation,
            Employee = !string.IsNullOrWhiteSpace(request.Employee) ? request.Employee : (lead.AssignedTo ?? ""),
            Outcome = !string.IsNullOrWhiteSpace(request.Outcome) ? request.Outcome : "Interested",
            Conversation = request.Conversation ?? "",
            Remarks = request.Remarks ?? ""
        };

        lead.Visits.Add(newVisit);

        if (!await TrySaveAsync($"add visit for lead '{id}'"))
        {
            return StatusCode(500, new ApiError { Message = "Failed to save visit to database." });
        }

        return Ok(new
        {
            success = true,
            message = "Visit saved successfully",
            leadId = lead.LeadId,
            visit = newVisit,
            lead = lead
        });
    }

    // POST /api/leads/{id}/requirements   (JSON body, no image)
    [HttpPost("{id}/requirements")]
    public ActionResult<Lead> AddRequirement(string id, [FromBody] AddRequirementRequest request)
    {
        var lead = GetVisibleLead(id);
        if (lead is null) return NotFound(new ApiError { Message = $"Lead '{id}' not found." });

        if (string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.Priority) || string.IsNullOrWhiteSpace(request.Status))
            return BadRequest(new ApiError { Message = "Title, Priority and Status are required." });

        lead.Requirements.Add(new RequirementEntry
        {
            Title = request.Title,
            Description = request.Description ?? "",
            Priority = request.Priority,
            ExpectedDate = request.ExpectedDate ?? "",
            Budget = request.Budget ?? "",
            Status = request.Status
        });

        return Ok(lead);
    }

    // POST /api/leads/{id}/requirements/upload   (multipart/form-data, with an optional PDF or image)
    [HttpPost("{id}/requirements/upload")]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<Lead>> AddRequirementWithImage(string id, [FromForm] string title, [FromForm] string? description,
        [FromForm] string priority, [FromForm] string? expectedDate, [FromForm] string? budget, [FromForm] string status,
        IFormFile? pdf, IFormFile? attachment, IFormFile? image)
    {
        var lead = GetVisibleLead(id);
        if (lead is null) return NotFound(new ApiError { Message = $"Lead '{id}' not found." });

        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(priority) || string.IsNullOrWhiteSpace(status))
            return BadRequest(new ApiError { Message = "Title, Priority and Status are required." });

        string imagePath = "";
        string attachmentPath = "";
        string attachmentFileName = "";

        var pdfFile = pdf ?? attachment;
        if (pdfFile is not null && pdfFile.Length > 0)
        {
            if (pdfFile.Length > 10 * 1024 * 1024)
                return BadRequest(new ApiError { Message = "PDF size must be 10 MB or less." });

            var ext = Path.GetExtension(pdfFile.FileName).ToLowerInvariant();
            if (ext != ".pdf")
                return BadRequest(new ApiError { Message = "Only PDF attachments are supported." });

            var uploadsFolder = Path.Combine(FinanceAttachmentService.UploadsPath, "requirements", "pdfs");
            Directory.CreateDirectory(uploadsFolder);
            var fileName = $"{Guid.NewGuid()}{ext}";
            var filePath = Path.Combine(uploadsFolder, fileName);
            await using (var stream = new FileStream(filePath, FileMode.Create))
                await pdfFile.CopyToAsync(stream);
            attachmentPath = $"/uploads/requirements/pdfs/{fileName}";
            attachmentFileName = pdfFile.FileName;
        }
        else if (image is not null && image.Length > 0)
        {
            if (image.Length > 5 * 1024 * 1024)
                return BadRequest(new ApiError { Message = "Image size must be 5 MB or less." });

            var allowedExtensions = new[] { ".jpg", ".jpeg", ".png", ".gif", ".webp" };
            var ext = Path.GetExtension(image.FileName).ToLowerInvariant();
            if (!allowedExtensions.Contains(ext))
                return BadRequest(new ApiError { Message = "Unsupported image type." });

            var uploadsFolder = Path.Combine(FinanceAttachmentService.UploadsPath, "requirements");
            Directory.CreateDirectory(uploadsFolder);
            var fileName = $"{Guid.NewGuid()}{ext}";
            var filePath = Path.Combine(uploadsFolder, fileName);
            await using var stream = new FileStream(filePath, FileMode.Create);
            await image.CopyToAsync(stream);
            imagePath = $"/uploads/requirements/{fileName}";
        }

        var requirement = new RequirementEntry
        {
            Title = title,
            Description = description ?? "",
            Priority = priority,
            ExpectedDate = expectedDate ?? "",
            Budget = budget ?? "",
            Status = status,
            ImagePath = imagePath,
            AttachmentPath = attachmentPath,
            AttachmentFileName = attachmentFileName
        };
        lead.Requirements.Add(requirement);
        await DbAccessor.Db.SaveChangesAsync();

        var attachmentUrl = string.IsNullOrWhiteSpace(attachmentPath)
            ? null
            : $"{Request.Scheme}://{Request.Host}{attachmentPath}";

        return Ok(new
        {
            success = true,
            message = "Requirement added successfully",
            leadId = lead.LeadId,
            requirement,
            attachmentPath,
            attachmentFileName,
            attachmentUrl,
            lead
        });
    }

    // POST /api/leads/{id}/assign
    [HttpPost("{id}/assign")]
    public ActionResult<Lead> AssignLead(string id, [FromBody] AssignLeadRequest request)
    {
        var lead = GetVisibleLead(id);
        if (lead is null) return NotFound(new ApiError { Message = $"Lead '{id}' not found." });

        if (string.IsNullOrWhiteSpace(request.AssignedEmployee) || string.IsNullOrWhiteSpace(request.AssignmentDate))
            return BadRequest(new ApiError { Message = "AssignedEmployee and AssignmentDate are required." });

        lead.AssignmentHistory.Add(new AssignmentEntry
        {
            AssignedEmployee = request.AssignedEmployee,
            AssignmentDate = request.AssignmentDate,
            Remarks = request.Remarks ?? ""
        });

        lead.AssignedTo = request.AssignedEmployee;
        lead.AssignedDate = request.AssignmentDate;

        return Ok(lead);
    }

    // ===================== FINANCE: ESTIMATION =====================

    // GET /api/leads/{id}/estimations
    [HttpGet("{id}/estimations")]
    public ActionResult<IEnumerable<EstimationEntry>> GetEstimations(string id)
    {
        var lead = GetVisibleLead(id);
        if (lead is null) return NotFound(new ApiError { Message = $"Lead '{id}' not found." });
        return Ok(lead.Estimations);
    }

    // POST /api/leads/{id}/estimations
    [HttpPost("{id}/estimations")]
    public async Task<IActionResult> AddEstimation(string id, [FromBody] EstimationRequest request)
    {
        if (request is null || request.Items is null || request.Items.Count == 0)
            return BadRequest(new ApiError { Message = "At least one line item is required." });

        var lead = GetVisibleLead(id);
        if (lead is null) return NotFound(new ApiError { Message = $"Lead '{id}' not found." });

        var entry = BuildEstimation(lead, LeadStore.NextEstimationNumber(), request);
        lead.Estimations.Add(entry);

        if (!await TrySaveAsync($"create estimation for lead '{id}'"))
        {
            return StatusCode(500, new ApiError { Message = "Failed to create estimation." });
        }

        return Ok(new
        {
            success = true,
            message = "Estimation created successfully",
            id = entry.Id,
            number = entry.Number,
            estimation = entry
        });
    }

    // PUT /api/leads/{id}/estimations/{number}
    [HttpPut("{id}/estimations/{number}")]
    public async Task<IActionResult> UpdateEstimation(string id, string number, [FromBody] EstimationRequest request)
    {
        var lead = GetVisibleLead(id);
        if (lead is null) return NotFound(new ApiError { Message = $"Lead '{id}' not found." });

        var existing = lead.Estimations.FirstOrDefault(e => e.Number == number);
        if (existing is null) return NotFound(new ApiError { Message = $"Estimation '{number}' not found." });

        var updated = BuildEstimation(lead, number, request);
        lead.Estimations[lead.Estimations.IndexOf(existing)] = updated;

        if (!await TrySaveAsync($"update estimation '{number}' for lead '{id}'"))
        {
            return StatusCode(500, new ApiError { Message = "Failed to update estimation." });
        }

        return Ok(new { success = true, message = "Estimation updated successfully", estimation = updated });
    }

    // DELETE /api/leads/{id}/estimations/{number}
    [HttpDelete("{id}/estimations/{number}")]
    public async Task<IActionResult> DeleteEstimation(string id, string number)
    {
        var lead = GetVisibleLead(id);
        if (lead is null) return NotFound(new ApiError { Message = $"Lead '{id}' not found." });

        var existing = lead.Estimations.FirstOrDefault(e => e.Number == number);
        if (existing is null) return NotFound(new ApiError { Message = $"Estimation '{number}' not found." });

        lead.Estimations.Remove(existing);

        if (!await TrySaveAsync($"delete estimation '{number}' for lead '{id}'"))
        {
            return StatusCode(500, new ApiError { Message = "Failed to delete estimation." });
        }

        return NoContent();
    }

    // ===================== FINANCE: QUOTATION =====================

    // GET /api/leads/{id}/quotations
    [HttpGet("{id}/quotations")]
    public ActionResult<IEnumerable<QuotationEntry>> GetQuotations(string id)
    {
        var lead = GetVisibleLead(id);
        if (lead is null) return NotFound(new ApiError { Message = $"Lead '{id}' not found." });
        return Ok(lead.Quotations);
    }

    // POST /api/leads/{id}/quotations
    [HttpPost("{id}/quotations")]
    public async Task<IActionResult> AddQuotation(string id, [FromBody] QuotationRequest request)
    {
        var lead = GetVisibleLead(id);
        if (lead is null) return NotFound(new ApiError { Message = $"Lead '{id}' not found." });

        var entry = BuildQuotation(lead, LeadStore.NextQuotationNumber(), request);
        lead.Quotations.Add(entry);

        if (!await TrySaveAsync($"create quotation for lead '{id}'"))
            return StatusCode(500, new ApiError { Message = "Failed to create quotation." });

        return Ok(new { success = true, message = "Quotation created successfully", id = entry.Id, number = entry.Number, quotation = entry });
    }

    // PUT /api/leads/{id}/quotations/{number}
    [HttpPut("{id}/quotations/{number}")]
    public async Task<IActionResult> UpdateQuotation(string id, string number, [FromBody] QuotationRequest request)
    {
        var lead = GetVisibleLead(id);
        if (lead is null) return NotFound(new ApiError { Message = $"Lead '{id}' not found." });

        var existing = lead.Quotations.FirstOrDefault(q => q.Number == number);
        if (existing is null) return NotFound(new ApiError { Message = $"Quotation '{number}' not found." });

        var updated = BuildQuotation(lead, number, request);
        lead.Quotations[lead.Quotations.IndexOf(existing)] = updated;

        if (!await TrySaveAsync($"update quotation '{number}' for lead '{id}'"))
            return StatusCode(500, new ApiError { Message = "Failed to update quotation." });

        return Ok(new { success = true, message = "Quotation updated successfully", quotation = updated });
    }

    // DELETE /api/leads/{id}/quotations/{number}
    [HttpDelete("{id}/quotations/{number}")]
    public async Task<IActionResult> DeleteQuotation(string id, string number)
    {
        var lead = GetVisibleLead(id);
        if (lead is null) return NotFound(new ApiError { Message = $"Lead '{id}' not found." });

        var existing = lead.Quotations.FirstOrDefault(q => q.Number == number);
        if (existing is null) return NotFound(new ApiError { Message = $"Quotation '{number}' not found." });

        lead.Quotations.Remove(existing);

        if (!await TrySaveAsync($"delete quotation '{number}' for lead '{id}'"))
            return StatusCode(500, new ApiError { Message = "Failed to delete quotation." });

        return NoContent();
    }

    // ===================== FINANCE: PROPOSAL =====================

    // GET /api/leads/{id}/proposals
    [HttpGet("{id}/proposals")]
    public ActionResult<IEnumerable<ProposalEntry>> GetProposals(string id)
    {
        var lead = GetVisibleLead(id);
        if (lead is null) return NotFound(new ApiError { Message = $"Lead '{id}' not found." });
        return Ok(lead.Proposals);
    }

    // POST /api/leads/{id}/proposals
    [HttpPost("{id}/proposals")]
    public async Task<IActionResult> AddProposal(string id, [FromBody] ProposalRequest request)
    {
        var lead = GetVisibleLead(id);
        if (lead is null) return NotFound(new ApiError { Message = $"Lead '{id}' not found." });

        if (string.IsNullOrWhiteSpace(request.Title))
            return BadRequest(new ApiError { Message = "Title is required." });

        var entry = BuildProposal(lead, LeadStore.NextProposalNumber(), request);
        lead.Proposals.Add(entry);

        if (!await TrySaveAsync($"create proposal for lead '{id}'"))
            return StatusCode(500, new ApiError { Message = "Failed to create proposal." });

        return Ok(new { success = true, message = "Proposal created successfully", id = entry.Id, number = entry.Number, proposal = entry });
    }

    // PUT /api/leads/{id}/proposals/{number}
    [HttpPut("{id}/proposals/{number}")]
    public async Task<IActionResult> UpdateProposal(string id, string number, [FromBody] ProposalRequest request)
    {
        var lead = GetVisibleLead(id);
        if (lead is null) return NotFound(new ApiError { Message = $"Lead '{id}' not found." });

        var existing = lead.Proposals.FirstOrDefault(p => p.Number == number);
        if (existing is null) return NotFound(new ApiError { Message = $"Proposal '{number}' not found." });

        var updated = BuildProposal(lead, number, request);
        lead.Proposals[lead.Proposals.IndexOf(existing)] = updated;

        if (!await TrySaveAsync($"update proposal '{number}' for lead '{id}'"))
            return StatusCode(500, new ApiError { Message = "Failed to update proposal." });

        return Ok(new { success = true, message = "Proposal updated successfully", proposal = updated });
    }

    // DELETE /api/leads/{id}/proposals/{number}
    [HttpDelete("{id}/proposals/{number}")]
    public async Task<IActionResult> DeleteProposal(string id, string number)
    {
        var lead = GetVisibleLead(id);
        if (lead is null) return NotFound(new ApiError { Message = $"Lead '{id}' not found." });

        var existing = lead.Proposals.FirstOrDefault(p => p.Number == number);
        if (existing is null) return NotFound(new ApiError { Message = $"Proposal '{number}' not found." });

        lead.Proposals.Remove(existing);

        if (!await TrySaveAsync($"delete proposal '{number}' for lead '{id}'"))
            return StatusCode(500, new ApiError { Message = "Failed to delete proposal." });

        return NoContent();
    }

    // ===================== FINANCE: PDF UPLOADS (multipart/form-data) =====================

    // POST /api/leads/{id}/estimations/upload   multipart: notes, status, pdf
    [HttpPost("{id}/estimations/upload")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(FinanceAttachmentService.MaxFileSizeBytes + 1024 * 1024)]
    public async Task<IActionResult> UploadEstimation(string id, [FromForm] string? notes, [FromForm] string? status, IFormFile? pdf)
    {
        var lead = GetVisibleLead(id);
        if (lead is null) return NotFound(new ApiError { Message = $"Lead '{id}' not found." });

        var (path, fileName, error) = await SaveFinancePdfAsync(pdf, "estimations");
        if (error is not null) return BadRequest(new ApiError { Message = error });

        var entry = new EstimationEntry
        {
            AdminId = lead.AdminId,
            Number = LeadStore.NextEstimationNumber(),
            Date = DateTime.Today.ToString("yyyy-MM-dd"),
            LeadCustomer = $"{lead.LeadName} ({lead.CompanyName})",
            Notes = notes?.Trim() ?? "",
            Status = string.IsNullOrWhiteSpace(status) ? "Draft" : status.Trim(),
            AttachmentPath = path,
            AttachmentFileName = fileName
        };
        lead.Estimations.Add(entry);

        if (!await TrySaveAsync($"upload estimation for lead '{id}'"))
        {
            FinanceAttachmentService.Delete(path);
            return StatusCode(500, new ApiError { Message = "Failed to upload estimation." });
        }

        return Ok(new
        {
            success = true,
            message = "Estimation uploaded successfully",
            id = entry.Id,
            number = entry.Number,
            attachmentPath = path,
            attachmentFileName = fileName,
            attachmentUrl = ToAbsoluteUrl(path),
            estimation = entry
        });
    }

    // POST /api/leads/{id}/quotations/upload   multipart: notes, status, pdf
    [HttpPost("{id}/quotations/upload")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(FinanceAttachmentService.MaxFileSizeBytes + 1024 * 1024)]
    public async Task<IActionResult> UploadQuotation(string id, [FromForm] string? notes, [FromForm] string? status, IFormFile? pdf)
    {
        var lead = GetVisibleLead(id);
        if (lead is null) return NotFound(new ApiError { Message = $"Lead '{id}' not found." });

        var (path, fileName, error) = await SaveFinancePdfAsync(pdf, "quotations");
        if (error is not null) return BadRequest(new ApiError { Message = error });

        var entry = new QuotationEntry
        {
            AdminId = lead.AdminId,
            Number = LeadStore.NextQuotationNumber(),
            Date = DateTime.Today.ToString("yyyy-MM-dd"),
            LeadCustomer = $"{lead.LeadName} ({lead.CompanyName})",
            Notes = notes?.Trim() ?? "",
            Status = string.IsNullOrWhiteSpace(status) ? "Draft" : status.Trim(),
            AttachmentPath = path,
            AttachmentFileName = fileName
        };
        lead.Quotations.Add(entry);

        if (!await TrySaveAsync($"upload quotation for lead '{id}'"))
        {
            FinanceAttachmentService.Delete(path);
            return StatusCode(500, new ApiError { Message = "Failed to upload quotation." });
        }

        return Ok(new
        {
            success = true,
            message = "Quotation uploaded successfully",
            id = entry.Id,
            number = entry.Number,
            attachmentPath = path,
            attachmentFileName = fileName,
            attachmentUrl = ToAbsoluteUrl(path),
            quotation = entry
        });
    }

    // POST /api/leads/{id}/proposals/upload   multipart: title, notes, status, pdf
    [HttpPost("{id}/proposals/upload")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(FinanceAttachmentService.MaxFileSizeBytes + 1024 * 1024)]
    public async Task<IActionResult> UploadProposal(string id, [FromForm] string? title, [FromForm] string? notes, [FromForm] string? status, IFormFile? pdf)
    {
        var lead = GetVisibleLead(id);
        if (lead is null) return NotFound(new ApiError { Message = $"Lead '{id}' not found." });

        if (string.IsNullOrWhiteSpace(title))
            return BadRequest(new ApiError { Message = "Title is required." });

        var (path, fileName, error) = await SaveFinancePdfAsync(pdf, "proposals");
        if (error is not null) return BadRequest(new ApiError { Message = error });

        var entry = new ProposalEntry
        {
            AdminId = lead.AdminId,
            Number = LeadStore.NextProposalNumber(),
            Date = DateTime.Today.ToString("yyyy-MM-dd"),
            LeadCustomer = $"{lead.LeadName} ({lead.CompanyName})",
            Title = title.Trim(),
            Notes = notes?.Trim() ?? "",
            Status = string.IsNullOrWhiteSpace(status) ? "Draft" : status.Trim(),
            AttachmentPath = path,
            AttachmentFileName = fileName
        };
        lead.Proposals.Add(entry);

        if (!await TrySaveAsync($"upload proposal for lead '{id}'"))
        {
            FinanceAttachmentService.Delete(path);
            return StatusCode(500, new ApiError { Message = "Failed to upload proposal." });
        }

        return Ok(new
        {
            success = true,
            message = "Proposal uploaded successfully",
            id = entry.Id,
            number = entry.Number,
            attachmentPath = path,
            attachmentFileName = fileName,
            attachmentUrl = ToAbsoluteUrl(path),
            proposal = entry
        });
    }

    /// <summary>Validates that a PDF was sent (required, .pdf only, max 10 MB) and stores it under uploads/finance/{kind}/.</summary>
    private static async Task<(string Path, string FileName, string? Error)> SaveFinancePdfAsync(IFormFile? pdf, string kind)
    {
        if (pdf is null || pdf.Length == 0)
            return ("", "", "PDF file is required (form field 'pdf').");

        if (!string.Equals(Path.GetExtension(pdf.FileName), ".pdf", StringComparison.OrdinalIgnoreCase))
            return ("", "", "Only PDF files are supported.");

        if (pdf.Length > FinanceAttachmentService.MaxFileSizeBytes)
            return ("", "", "PDF size must be 10 MB or less.");

        return await FinanceAttachmentService.SaveAsync(pdf, kind);
    }

    private string? ToAbsoluteUrl(string? relativePath) =>
        string.IsNullOrWhiteSpace(relativePath) ? null : $"{Request.Scheme}://{Request.Host}{relativePath}";

    /// <summary>403 result when the company's subscription lead limit is reached, otherwise null.</summary>
    private async Task<ObjectResult?> LeadLimitResultAsync(int? adminId)
    {
        if (adminId is not > 0) return null;
        var (allowed, reason, current, maximum) = await new SubscriptionLimitService(_db).CanAddLeadAsync(adminId.Value);
        return allowed ? null : StatusCode(StatusCodes.Status403Forbidden, new { message = reason, current, max = maximum });
    }

    private static decimal ParseDec(string? s) => decimal.TryParse(s, out var v) ? v : 0;

    private static List<FinanceLineItem> ToLineItems(List<FinanceLineItemRequest> items) =>
        items.Select(i =>
        {
            var amount = ParseDec(i.Quantity) * ParseDec(i.Rate);
            return new FinanceLineItem { ItemName = i.ItemName, Quantity = i.Quantity, Rate = i.Rate, Amount = amount.ToString("0.##") };
        }).ToList();

    private static EstimationEntry BuildEstimation(Lead lead, string number, EstimationRequest request)
    {
        var items = ToLineItems(request.Items);
        var subtotal = items.Sum(i => ParseDec(i.Amount));
        var total = subtotal - ParseDec(request.Discount) + ParseDec(request.Tax);

        return new EstimationEntry
        {
            Number = number,
            Date = request.Date,
            LeadCustomer = $"{lead.LeadName} ({lead.CompanyName})",
            ProjectRequirement = request.ProjectRequirement,
            Items = items,
            Subtotal = subtotal.ToString("0.##"),
            Discount = request.Discount,
            Tax = request.Tax,
            Total = total.ToString("0.##"),
            ValidUntil = request.ValidUntil,
            TermsConditions = request.TermsConditions,
            Notes = request.Notes,
            Status = string.IsNullOrWhiteSpace(request.Status) ? "Draft" : request.Status
        };
    }

    private static QuotationEntry BuildQuotation(Lead lead, string number, QuotationRequest request)
    {
        var items = ToLineItems(request.Items);
        var subtotal = items.Sum(i => ParseDec(i.Amount));
        var grandTotal = subtotal - ParseDec(request.Discount) + ParseDec(request.Tax);

        return new QuotationEntry
        {
            Number = number,
            Date = request.Date,
            LeadCustomer = $"{lead.LeadName} ({lead.CompanyName})",
            ProjectRequirement = request.ProjectRequirement,
            Items = items,
            Subtotal = subtotal.ToString("0.##"),
            Discount = request.Discount,
            Tax = request.Tax,
            GrandTotal = grandTotal.ToString("0.##"),
            ValidUntil = request.ValidUntil,
            TermsConditions = request.TermsConditions,
            Notes = request.Notes,
            Status = string.IsNullOrWhiteSpace(request.Status) ? "Draft" : request.Status
        };
    }

    private static ProposalEntry BuildProposal(Lead lead, string number, ProposalRequest request) => new()
    {
        Number = number,
        Date = request.Date,
        LeadCustomer = $"{lead.LeadName} ({lead.CompanyName})",
        ProjectRequirement = request.ProjectRequirement,
        Title = request.Title,
        ScopeOfWork = request.ScopeOfWork,
        Description = request.Description,
        Deliverables = request.Deliverables,
        Timeline = request.Timeline,
        Budget = request.Budget,
        TermsConditions = request.TermsConditions,
        Notes = request.Notes,
        Status = string.IsNullOrWhiteSpace(request.Status) ? "Draft" : request.Status
    };
}

public class LeadImagesUploadRequest
{
    public List<IFormFile> Images { get; set; } = new();
    public string? Caption { get; set; }
}
