using CrmLeadManagement.Models;
using CrmLeadManagement.Security;
using CrmLeadManagement.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CrmLeadManagement.Controllers.Api;

[ApiController]
[Route("api/subscription")]
public class SubscriptionApiController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ISaaSPaymentService _paymentService;
    private readonly ILogger<SubscriptionApiController> _logger;

    public SubscriptionApiController(
        AppDbContext db,
        ISaaSPaymentService paymentService,
        ILogger<SubscriptionApiController> logger)
    {
        _db = db;
        _paymentService = paymentService;
        _logger = logger;
    }

    [HttpGet("plans")]
    [AllowAnonymous]
    public async Task<IActionResult> GetPlans()
    {
        var plans = await _db.SubscriptionPlans
            .Where(p => p.IsActive)
            .OrderBy(p => p.DisplayOrder)
            .Select(p => new
            {
                p.Id,
                p.Name,
                p.Code,
                p.Price,
                p.BillingInterval,
                maxUsers = p.MaxTeamMembers,
                p.TrialDays,
                p.Description,
                Features = p.Features != null ? p.Features.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : Array.Empty<string>(),
                p.IsPopular
            })
            .ToListAsync();

        return Ok(new { success = true, plans });
    }

    /// <summary>
    /// Company of the logged-in company administrator. Order creation and payment verification
    /// always act on this company – a company id sent in the request body is never trusted.
    /// </summary>
    private (int AdminId, IActionResult? Error) ResolveCompanyAdmin(int requestedAdminId)
    {
        var currentUser = PermissionChecker.GetCurrentUser(_db, User);
        if (currentUser == null)
            return (0, Unauthorized(new { success = false, message = "Please log in again." }));

        bool isAdmin = string.Equals(currentUser.Role, "Admin", StringComparison.OrdinalIgnoreCase)
                       || PermissionChecker.IsSuperAdmin(User, currentUser);
        if (!isAdmin)
            return (0, StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = "Only the company administrator can buy or change the plan." }));

        var adminId = currentUser.GetEffectiveAdminId() ?? currentUser.Id;
        if (PermissionChecker.IsSuperAdmin(User, currentUser) && requestedAdminId > 0)
            adminId = requestedAdminId; // Super Admin may act for a company
        else if (requestedAdminId > 0 && requestedAdminId != adminId)
            return (0, StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = "You can only manage your own company's subscription." }));

        return (adminId, null);
    }

    public class CreateOrderRequest
    {
        /// <summary>Optional. Ignored for company admins (their own company is used).</summary>
        public int AdminId { get; set; }
        public int PlanId { get; set; }
        public string BillingInterval { get; set; } = "Monthly";
    }

    [HttpPost("create-order")]
    [Authorize(AuthenticationSchemes = CookieAuthenticationDefaults.AuthenticationScheme + "," + BearerTokenAuthenticationHandler.SchemeName)]
    public async Task<IActionResult> CreateOrder([FromBody] CreateOrderRequest request)
    {
        if (request.PlanId <= 0)
        {
            return BadRequest(new { success = false, message = "Plan ID is required." });
        }

        var (adminId, error) = ResolveCompanyAdmin(request.AdminId);
        if (error != null) return error;

        var result = await _paymentService.CreateSubscriptionOrderAsync(adminId, request.PlanId, request.BillingInterval);
        if (!result.Success)
        {
            return BadRequest(new { success = false, message = result.Message });
        }

        return Ok(new
        {
            success = true,
            orderId = result.OrderId,
            keyId = result.KeyId,
            amountPaise = result.AmountPaise,
            amountRupees = result.AmountRupees,
            currency = result.Currency,
            planName = result.PlanName,
            companyName = result.CompanyName,
            contactEmail = result.ContactEmail,
            contactPhone = result.ContactPhone
        });
    }

    public class VerifyPaymentRequest
    {
        public string RazorpayOrderId { get; set; } = "";
        public string RazorpayPaymentId { get; set; } = "";
        public string RazorpaySignature { get; set; } = "";
        /// <summary>Optional. Ignored for company admins (their own company is used).</summary>
        public int AdminId { get; set; }
        public int PlanId { get; set; }
    }

    [HttpPost("verify-payment")]
    [Authorize(AuthenticationSchemes = CookieAuthenticationDefaults.AuthenticationScheme + "," + BearerTokenAuthenticationHandler.SchemeName)]
    public async Task<IActionResult> VerifyPayment([FromBody] VerifyPaymentRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.RazorpayOrderId) || string.IsNullOrWhiteSpace(request.RazorpayPaymentId))
        {
            return BadRequest(new { success = false, message = "OrderId and PaymentId are required." });
        }

        var (adminId, error) = ResolveCompanyAdmin(request.AdminId);
        if (error != null) return error;

        var (success, message) = await _paymentService.VerifyAndActivateSubscriptionAsync(
            request.RazorpayOrderId,
            request.RazorpayPaymentId,
            request.RazorpaySignature,
            adminId,
            request.PlanId);

        if (!success)
        {
            return BadRequest(new { success = false, message });
        }

        return Ok(new { success = true, message });
    }
}

