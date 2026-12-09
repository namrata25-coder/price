using System.ComponentModel.DataAnnotations;
using System.Text.Json;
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
/// Mobile/App JSON &amp; Multipart REST API for Portfolio Services.
/// Base route: /api/v1/app/services
/// Supports GET, POST (multipart/form-data &amp; JSON), PUT (multipart/form-data &amp; JSON), DELETE.
/// </summary>
[ApiController]
[Route("api/v1/app/services")]
[Produces("application/json")]
[Authorize(AuthenticationSchemes = CookieAuthenticationDefaults.AuthenticationScheme + "," + BearerTokenAuthenticationHandler.SchemeName)]
public class AppServiceController : ControllerBase
{
    private const int MaxPageSize = 100;
    private readonly AppDbContext _db;
    private readonly ILogger<AppServiceController> _logger;
    private readonly IWebHostEnvironment _env;

    public AppServiceController(AppDbContext db, ILogger<AppServiceController> logger, IWebHostEnvironment env)
    {
        _db = db;
        _logger = logger;
        _env = env;
    }

    /// <summary>
    /// GET /api/v1/app/services?search=crm&amp;type=Web&amp;page=1&amp;pageSize=20
    /// Lists the current company's portfolio services including ImagePath and ImageUrl.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] string? search = null,
        [FromQuery] string? type = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        if (!CanPerform("View")) return Forbidden("You do not have permission to view services.");

        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var query = ServicesForCurrentUser().AsNoTracking();
        if (!string.IsNullOrWhiteSpace(type))
        {
            var t = type.Trim();
            query = query.Where(s => s.Type == t);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(s => s.ProjectName.Contains(term) ||
                                     s.Description.Contains(term) ||
                                     s.Features.Contains(term) ||
                                     s.Type.Contains(term));
        }

        var totalCount = await query.CountAsync();
        var services = await query.OrderByDescending(s => s.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        var result = new AppServiceListDto
        {
            Items = services.Select(ToDto).ToList(),
            Page = page,
            PageSize = pageSize,
            TotalCount = totalCount,
            TotalPages = (int)Math.Ceiling(totalCount / (double)pageSize)
        };
        return Ok(AppApiResponse<AppServiceListDto>.Ok(result, "Services retrieved successfully."));
    }

    /// <summary>GET /api/v1/app/services/5</summary>
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        if (!CanPerform("View")) return Forbidden("You do not have permission to view services.");
        var service = await ServicesForCurrentUser()
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == id);
        if (service == null) return NotFound(AppApiErrorResponse.Fail("Service not found."));

        return Ok(AppApiResponse<AppServiceDto>.Ok(ToDto(service), "Service retrieved successfully."));
    }

    /// <summary>
    /// POST /api/v1/app/services/leads
    /// Creates a lead associated with a service selected by serviceId in the JSON body.
    /// </summary>
    [HttpPost("leads")]
    [ProducesResponseType(typeof(AppApiResponse<Lead>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(AppApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(AppApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(AppApiErrorResponse), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> CreateServiceLead(
        [FromBody] AppServiceLeadInputDto? input,
        [FromServices] ISubscriptionLimitService limitService,
        CancellationToken cancellationToken)
    {
        var currentUser = CurrentUser();
        if (!CanCreateLead(currentUser))
            return Forbidden("You do not have permission to create leads.");
        if (input == null)
            return BadRequest(AppApiErrorResponse.Fail("Request body is required."));
        if (!ModelState.IsValid)
            return ValidationFailure();
        if (string.IsNullOrWhiteSpace(input.LeadName) ||
            string.IsNullOrWhiteSpace(input.CompanyName) ||
            string.IsNullOrWhiteSpace(input.MobileNumber) ||
            string.IsNullOrWhiteSpace(input.Email))
        {
            return BadRequest(AppApiErrorResponse.Fail(
                "ServiceId, LeadName, CompanyName, MobileNumber and Email are required."));
        }

        var service = await ServicesForCurrentUser()
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == input.ServiceId, cancellationToken);
        if (service == null)
            return NotFound(AppApiErrorResponse.Fail($"Service '{input.ServiceId}' not found."));

        var tenantId = currentUser?.GetEffectiveAdminId();
        if (tenantId is > 0)
        {
            var (allowed, reason, current, maximum) = await limitService.CanAddLeadAsync(tenantId.Value);
            if (!allowed)
            {
                return StatusCode(StatusCodes.Status403Forbidden,
                    AppApiErrorResponse.Fail(reason, new { current, max = maximum }));
            }
        }

        var serviceType = input.ServiceType?.Trim();
        if (!string.IsNullOrWhiteSpace(serviceType) &&
            !string.Equals(serviceType, "Web", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(serviceType, "App", StringComparison.OrdinalIgnoreCase)) &&
            !string.Equals(serviceType, "both", StringComparison.OrdinalIgnoreCase)) ;
            
        {
            return BadRequest(AppApiErrorResponse.Fail("ServiceType must be either 'Web' or 'App'."));
        }

        TaxMaster? selectedTax = null;
        if (input.TaxId is > 0)
        {
            var taxes = await ProductLookupHelper.GetDynamicProductTaxesAsync(_db, currentUser);
            selectedTax = taxes.FirstOrDefault(tax => tax.Id == input.TaxId.Value);
            if (selectedTax == null)
                return BadRequest(AppApiErrorResponse.Fail("Select an active tax available to your company."));
        }

        var taxRate = selectedTax?.TaxRate ?? 0m;
        var taxAmount = ProductLookupHelper.ComputeTaxAmount(service.Price, taxRate);
        var serviceDetailsJson = JsonSerializer.Serialize(new
        {
            service.Id,
            service.ProjectName,
            service.Category,
            Type = string.IsNullOrWhiteSpace(serviceType) ? service.Type : serviceType,
            service.Description,
            service.Features,
            service.Price,
            service.DemoLink,
            service.ImagePath,
            TechStack = string.Join(", ", (input.TechStack ?? new()).Where(value => !string.IsNullOrWhiteSpace(value))),
            Platforms = string.Join(", ", (input.Platforms ?? new()).Where(value => !string.IsNullOrWhiteSpace(value))),
            PricingRange = string.IsNullOrWhiteSpace(input.PricingRange) ? service.PricingRange : input.PricingRange.Trim(),
            DeliveryTime = string.IsNullOrWhiteSpace(input.DeliveryTime) ? service.DeliveryTime : input.DeliveryTime.Trim(),
            SelectedTaxId = selectedTax?.Id,
            TaxName = selectedTax?.TaxName ?? "No Tax",
            TaxType = selectedTax?.TaxType ?? "",
            TaxRate = taxRate,
            TaxAmount = taxAmount,
            TotalPrice = service.Price + taxAmount
        });

        var today = DateTime.UtcNow.ToString("yyyy-MM-dd");
        var lead = new Lead
        {
            LeadId = LeadStore.NextId(),
            LeadName = input.LeadName.Trim(),
            CompanyName = input.CompanyName.Trim(),
            MobileNumber = input.MobileNumber.Trim(),
            Email = input.Email.Trim(),
            Designation = input.Designation?.Trim(),
            Address = input.Address?.Trim(),
            City = input.City?.Trim(),
            State = input.State?.Trim(),
            Country = input.Country?.Trim(),
            Location = string.Join(", ", new[] { input.Address, input.City, input.State, input.Country }
                .Where(value => !string.IsNullOrWhiteSpace(value))),
            Source = input.Source?.Trim(),
            LeadStatus = input.LeadStatus?.Trim(),
            AssignedTo = input.AssignedTo?.Trim(),
            Priority = string.IsNullOrWhiteSpace(input.Priority) ? "Medium" : input.Priority.Trim(),
            FollowUpDate = input.FollowUpDate?.Trim(),
            Remarks = input.Remarks?.Trim(),
            CreatedDate = today,
            AssignedDate = today,
            ServiceId = service.Id,
            ServiceDetailsJson = serviceDetailsJson,
            AdminId = tenantId,
            AdminCode = currentUser?.AdminCode
        };
        _db.Leads.Add(lead);

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex)
        {
            _db.Entry(lead).State = EntityState.Detached;
            _logger.LogError(ex, "App API: failed to create service lead for service {ServiceId}", service.Id);
            return SaveFailure("Service lead could not be saved. Please try again or contact support.");
        }

        return StatusCode(StatusCodes.Status201Created,
            AppApiResponse<Lead>.Ok(lead, "Service lead created successfully."));
    }

    /// <summary>POST /api/v1/app/services (multipart/form-data with image upload)</summary>
    [HttpPost]
    [Consumes("multipart/form-data")]
    public Task<IActionResult> CreateFromForm([FromForm] AppServiceInputModel? input) => CreateCoreAsync(input);

    /// <summary>POST /api/v1/app/services (application/json)</summary>
    [HttpPost]
    [Consumes("application/json")]
    public Task<IActionResult> CreateFromJson([FromBody] AppServiceInputModel? input) => CreateCoreAsync(input);

    /// <summary>PUT /api/v1/app/services/5 (multipart/form-data with optional image upload)</summary>
    [HttpPut("{id:int}")]
    [Consumes("multipart/form-data")]
    public Task<IActionResult> UpdateFromForm(int id, [FromForm] AppServiceInputModel? input) => UpdateCoreAsync(id, input);

    /// <summary>PUT /api/v1/app/services/5 (application/json)</summary>
    [HttpPut("{id:int}")]
    [Consumes("application/json")]
    public Task<IActionResult> UpdateFromJson(int id, [FromBody] AppServiceInputModel? input) => UpdateCoreAsync(id, input);

    /// <summary>DELETE /api/v1/app/services/5</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        if (!CanPerform("Delete")) return Forbidden("You do not have permission to delete services.");
        var service = await EditableServicesForCurrentUser()
            .FirstOrDefaultAsync(s => s.Id == id);
        if (service == null) return NotFound(AppApiErrorResponse.Fail("Service not found."));

        var imagePath = service.ImagePath;
        _db.PortfolioServices.Remove(service);

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
        {
            _logger.LogError(ex, "App API: failed to delete service {ServiceId}", id);
            _db.Entry(service).State = EntityState.Unchanged;
            return SaveFailure("Service could not be deleted. Please try again or contact support.");
        }

        PortfolioImageHelper.DeleteImage(_env, imagePath);
        return Ok(AppApiResponse.Ok("Service deleted successfully."));
    }

    private async Task<IActionResult> CreateCoreAsync(AppServiceInputModel? input)
    {
        if (!CanPerform("Create")) return Forbidden("You do not have permission to create services.");
        if (input == null) return BadRequest(AppApiErrorResponse.Fail("Request body is required."));

        NormalizeInputDemoLink(input);
        var model = new AppServiceValidationModel
        {
            ProjectName = input.ProjectName ?? "",
            Type = input.Type ?? "",
            Description = input.Description ?? "",
            Features = input.Features ?? "",
            Price = input.Price,
            DemoLink = input.DemoLink
        };
        if (!TryValidateModel(model) || model.Price is null) return ValidationFailure();

        var file = PortfolioImageHelper.PickFile(input.Image, input.File, Request);
        var imageError = PortfolioImageHelper.ValidateImage(file);
        if (imageError != null) return BadRequest(AppApiErrorResponse.Fail(imageError));

        string? imagePath = file != null
            ? await PortfolioImageHelper.SaveImageAsync(_env, "services", file)
            : (string.IsNullOrWhiteSpace(input.ImagePath) ? null : input.ImagePath.Trim());

        var user = CurrentUser();
        var service = new PortfolioService
        {
            AdminId = PermissionChecker.IsSuperAdmin(user) ? null : user?.GetEffectiveAdminId(),
            ProjectName = model.ProjectName.Trim(),
            Category = string.IsNullOrWhiteSpace(input.Category) ? "Other" : input.Category.Trim(),
            Type = model.Type.Trim(),
            Description = model.Description.Trim(),
            Features = CleanFeatures(model.Features),
            Price = model.Price.Value,
            PricingRange = CleanOptional(input.PricingRange),
            DeliveryTime = CleanOptional(input.DeliveryTime),
            DemoLink = string.IsNullOrWhiteSpace(model.DemoLink) ? null : model.DemoLink.Trim(),
            ImagePath = imagePath
        };
        _db.PortfolioServices.Add(service);

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
        {
            _db.Entry(service).State = EntityState.Detached;
            if (file != null) PortfolioImageHelper.DeleteImage(_env, imagePath);
            _logger.LogError(ex, "App API: failed to save new service '{ProjectName}'", service.ProjectName);
            return SaveFailure("Service could not be saved to the database. Please try again or contact support.");
        }

        return CreatedAtAction(nameof(GetById), new { id = service.Id },
            AppApiResponse<AppServiceDto>.Ok(ToDto(service), "Service created successfully."));
    }

    private async Task<IActionResult> UpdateCoreAsync(int id, AppServiceInputModel? input)
    {
        if (!CanPerform("Edit")) return Forbidden("You do not have permission to update services.");
        if (input == null) return BadRequest(AppApiErrorResponse.Fail("Request body is required."));

        var service = await EditableServicesForCurrentUser()
            .FirstOrDefaultAsync(s => s.Id == id);
        if (service == null) return NotFound(AppApiErrorResponse.Fail("Service not found."));

        NormalizeInputDemoLink(input);

        if (!string.IsNullOrWhiteSpace(input.ProjectName))
            service.ProjectName = input.ProjectName.Trim();
        if (!string.IsNullOrWhiteSpace(input.Category))
            service.Category = input.Category.Trim();
        if (!string.IsNullOrWhiteSpace(input.Type))
        {
            if (!string.Equals(input.Type.Trim(), "Web", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(input.Type.Trim(), "App", StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest(AppApiErrorResponse.Fail("Type must be Web or App."));
            }
            service.Type = input.Type.Trim();
        }
        if (input.Description != null)
            service.Description = input.Description.Trim();
        if (input.Features != null)
            service.Features = CleanFeatures(input.Features);
        if (input.Price.HasValue && input.Price.Value >= 0)
            service.Price = input.Price.Value;
        if (input.PricingRange != null)
            service.PricingRange = CleanOptional(input.PricingRange);
        if (input.DeliveryTime != null)
            service.DeliveryTime = CleanOptional(input.DeliveryTime);
        if (input.DemoLink != null)
            service.DemoLink = string.IsNullOrWhiteSpace(input.DemoLink) ? null : input.DemoLink.Trim();

        var file = PortfolioImageHelper.PickFile(input.Image, input.File, Request);
        if (file != null)
        {
            var imageError = PortfolioImageHelper.ValidateImage(file);
            if (imageError != null) return BadRequest(AppApiErrorResponse.Fail(imageError));

            PortfolioImageHelper.DeleteImage(_env, service.ImagePath);
            service.ImagePath = await PortfolioImageHelper.SaveImageAsync(_env, "services", file);
        }
        else if (!string.IsNullOrWhiteSpace(input.ImagePath))
        {
            service.ImagePath = input.ImagePath.Trim();
        }

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
        {
            _logger.LogError(ex, "App API: failed to update service {ServiceId}", id);
            await _db.Entry(service).ReloadAsync();
            return SaveFailure("Service changes could not be saved to the database. Please try again or contact support.");
        }

        return Ok(AppApiResponse<AppServiceDto>.Ok(ToDto(service), "Service updated successfully."));
    }

    private UserRoleEntry? CurrentUser() => PermissionChecker.GetCurrentUser(_db, User);

    private bool CanPerform(string action) =>
        PermissionChecker.CanPerformAction(_db, User, "Product", action);

    private bool CanCreateLead(UserRoleEntry? currentUser) =>
        PermissionChecker.IsAdmin(User, currentUser) ||
        PermissionChecker.IsSuperAdmin(User, currentUser) ||
        PermissionChecker.HasModulePermission(_db, currentUser, "Lead List", "Create") ||
        PermissionChecker.HasModulePermission(_db, currentUser, "Assigned Leads", "Create");

    private IQueryable<PortfolioService> ServicesForCurrentUser() =>
        ProductDataScope.Services(_db, CurrentUser());

    private IQueryable<PortfolioService> EditableServicesForCurrentUser() =>
        ProductDataScope.EditableServices(_db, CurrentUser());

    private IActionResult Forbidden(string message) =>
        StatusCode(StatusCodes.Status403Forbidden, AppApiErrorResponse.Fail(message));

    private IActionResult SaveFailure(string message) =>
        StatusCode(StatusCodes.Status500InternalServerError, AppApiErrorResponse.Fail(message));

    private IActionResult ValidationFailure()
    {
        var errors = ModelState
            .Where(item => item.Value?.Errors.Count > 0)
            .ToDictionary(
                item => item.Key,
                item => item.Value!.Errors
                    .Select(error => string.IsNullOrWhiteSpace(error.ErrorMessage) ? "Invalid value." : error.ErrorMessage)
                    .ToArray());
        return BadRequest(AppApiErrorResponse.Fail("Service validation failed.", errors));
    }

    private static void NormalizeInputDemoLink(AppServiceInputModel input)
    {
        var trimmed = input.DemoLink?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            input.DemoLink = null;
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

    private static string CleanFeatures(string features) =>
        string.Join("\n", SplitFeatures(features));

    private static string? CleanOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static List<string> SplitFeatures(string? features) =>
        (features ?? "")
            .Split('\n')
            .Select(f => f.Trim())
            .Where(f => f.Length > 0)
            .Distinct()
            .ToList();

    private AppServiceDto ToDto(PortfolioService service) => new()
    {
        Id = service.Id,
        ProjectName = service.ProjectName,
        Category = service.Category,
        Type = service.Type,
        Description = service.Description,
        Features = service.Features,
        FeatureList = SplitFeatures(service.Features),
        Price = service.Price,
        PricingRange = service.PricingRange,
        DeliveryTime = service.DeliveryTime,
        DemoLink = service.DemoLink,
        ImagePath = service.ImagePath,
        ImageUrl = PortfolioImageHelper.ToImageUrl(Request, service.ImagePath)
    };

    private sealed class AppServiceValidationModel : IValidatableObject
    {
        [Required(ErrorMessage = "Project name is required.")]
        [StringLength(200)]
        public string ProjectName { get; init; } = "";

        [Required(ErrorMessage = "Select a service type.")]
        [RegularExpression("^(Web|App)$", ErrorMessage = "Select Web or App.")]
        public string Type { get; init; } = "";

        [Required(ErrorMessage = "Description is required.")]
        [StringLength(4000)]
        public string Description { get; init; } = "";

        [Required(ErrorMessage = "At least one feature is required.")]
        [StringLength(4000)]
        public string Features { get; init; } = "";

        [Required(ErrorMessage = "Price is required.")]
        [Range(typeof(decimal), "0", "9999999999999999.99", ErrorMessage = "Price must be 0 or more.")]
        public decimal? Price { get; init; }

        [StringLength(2048)]
        public string? DemoLink { get; init; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (!string.IsNullOrWhiteSpace(DemoLink) &&
                (!Uri.TryCreate(DemoLink, UriKind.Absolute, out var uri) ||
                 (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
                 !uri.Host.Contains('.')))
            {
                yield return new ValidationResult(
                    "Enter a valid demo URL, e.g. www.example.com/demo",
                    new[] { nameof(DemoLink) });
            }
        }
    }
}

public class AppServiceInputModel
{
    public string? ProjectName { get; set; }
    public string? Category { get; set; }
    public string? Type { get; set; }
    public string? Description { get; set; }
    public string? Features { get; set; }
    public decimal? Price { get; set; }
    [StringLength(100)]
    public string? PricingRange { get; set; }
    [StringLength(100)]
    public string? DeliveryTime { get; set; }
    public string? DemoLink { get; set; }
    public string? ImagePath { get; set; }
    public IFormFile? Image { get; set; }
    public IFormFile? File { get; set; }
}

public class AppServiceDto
{
    public int Id { get; set; }
    public string ProjectName { get; set; } = "";
    public string Category { get; set; } = "";
    public string Type { get; set; } = "";
    public string Description { get; set; } = "";
    public string Features { get; set; } = "";
    public List<string> FeatureList { get; set; } = new();
    public decimal Price { get; set; }
    public string? PricingRange { get; set; }
    public string? DeliveryTime { get; set; }
    public string? DemoLink { get; set; }
    public string? ImagePath { get; set; }
    public string? ImageUrl { get; set; }
}

public class AppServiceListDto
{
    public List<AppServiceDto> Items { get; set; } = new();
    public int Page { get; set; }
    public int PageSize { get; set; }
    public int TotalCount { get; set; }
    public int TotalPages { get; set; }
}
