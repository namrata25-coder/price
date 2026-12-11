using System.Security.Claims;
using CrmLeadManagement.Models;
using CrmLeadManagement.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CrmLeadManagement.Security;

/// <summary>
/// Enforces the company's subscription on every request:
///  1. Expired / Suspended / Cancelled → CRM modules are blocked (web: Subscription page, API: 402).
///  2. Modules that are not part of the company's plan (Super Admin → Plans &amp; Pricing → Modules)
///     are blocked (web: Subscription page with an upgrade message, API: 403 with upgradeRequired).
///  3. The plan's allowed modules are stored in HttpContext.Items so the sidebar and permission
///     checks (PermissionChecker) hide what the plan does not include.
/// Super Admin is never restricted.
/// </summary>
public class SubscriptionGateMiddleware
{
    private readonly RequestDelegate _next;

    public SubscriptionGateMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    private static bool IsStaticAsset(string path) =>
        path.StartsWith("/css") ||
        path.StartsWith("/js") ||
        path.StartsWith("/lib") ||
        path.StartsWith("/uploads") ||
        path.StartsWith("/images") ||
        path.StartsWith("/favicon.ico");

    /// <summary>Pages that must keep working even when the plan has ended (renewal, login/logout, Super Admin).</summary>
    private static bool IsAlwaysAllowed(string path) =>
        path.StartsWith("/subscription") ||
        path.StartsWith("/auth/logout") ||
        path.StartsWith("/auth/login") ||
        path.StartsWith("/api/auth") ||
        path.StartsWith("/api/v1/app/auth") ||
        path.Equals("/login") ||
        path.Equals("/logout") ||
        path.StartsWith("/superadmin") ||
        path.StartsWith("/api/superadmin") ||
        path.StartsWith("/api/subscription");

    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path.Value?.ToLowerInvariant() ?? "";
        if (IsStaticAsset(path))
        {
            await _next(context);
            return;
        }

        // Website requests are signed in with the cookie (default scheme). Mobile/app requests carry
        // "Authorization: Bearer ..." which is only checked at the endpoint, so read it here too –
        // otherwise app users would never be stopped when the plan ends.
        var principal = context.User;
        if (principal.Identity?.IsAuthenticated != true &&
            context.Request.Headers.Authorization.ToString().StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            var bearer = await context.AuthenticateAsync(BearerTokenAuthenticationHandler.SchemeName);
            if (bearer.Succeeded && bearer.Principal != null) principal = bearer.Principal;
        }

        // Unauthenticated users are handled by the standard auth pipeline
        if (principal.Identity?.IsAuthenticated != true || principal.IsInRole("Super Admin"))
        {
            await _next(context);
            return;
        }

        using var scope = context.RequestServices.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var authEmail = principal.FindFirst(ClaimTypes.Email)?.Value;
        var currentUser = string.IsNullOrWhiteSpace(authEmail) ? null : db.Users.FirstOrDefault(u => u.Email == authEmail);
        if (currentUser == null || string.Equals(currentUser.Role, "Super Admin", StringComparison.OrdinalIgnoreCase))
        {
            await _next(context);
            return;
        }

        var effectiveAdminId = currentUser.GetEffectiveAdminId() ?? currentUser.Id;
        if (effectiveAdminId <= 0)
        {
            await _next(context);
            return;
        }

        var nowUtc = DateTime.UtcNow;
        var sub = db.CompanySubscriptions.FirstOrDefault(s => s.AdminId == effectiveAdminId);

        // Modules of the company's plan → used by the sidebar / PermissionChecker in this request.
        HashSet<string>? allowedModules = null;
        if (sub != null)
        {
            var planModules = db.SubscriptionPlans.AsNoTracking()
                .Where(p => p.Id == sub.PlanId)
                .Select(p => p.AllowedModules)
                .FirstOrDefault();
            allowedModules = PlanModuleCatalog.ParseAllowed(planModules);
        }
        context.Items[PlanModuleCatalog.HttpContextItemKey] = allowedModules;

        if (IsAlwaysAllowed(path))
        {
            await _next(context);
            return;
        }

        // 1. Plan ended / suspended / cancelled → block the CRM
        if (SubscriptionLifecycle.IsBlocked(sub, nowUtc))
        {
            if (sub != null && nowUtc > sub.EndDate &&
                (string.Equals(sub.Status, SubscriptionLifecycle.StatusTrial, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(sub.Status, SubscriptionLifecycle.StatusActive, StringComparison.OrdinalIgnoreCase)))
            {
                sub.Status = SubscriptionLifecycle.StatusExpired;
                try { db.SaveChanges(); } catch { /* status is re-evaluated on the next request */ }
            }

            var status = sub?.Status ?? SubscriptionLifecycle.StatusExpired;
            string message = string.Equals(status, SubscriptionLifecycle.StatusSuspended, StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(status, SubscriptionLifecycle.StatusCancelled, StringComparison.OrdinalIgnoreCase)
                ? $"Your company subscription is {status.ToLowerInvariant()}. Please contact support or choose a plan to continue."
                : $"Your {(sub?.PlanName ?? "plan")} ended on {(sub?.EndDate ?? nowUtc):dd MMM yyyy}. Access to CRM modules has stopped. Please renew or upgrade your plan to continue.";

            if (path.StartsWith("/api/"))
            {
                context.Response.StatusCode = StatusCodes.Status402PaymentRequired;
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsync(System.Text.Json.JsonSerializer.Serialize(new
                {
                    success = false,
                    isExpired = true,
                    status,
                    message
                }));
                return;
            }

            context.Response.Redirect("/Subscription?expired=true");
            return;
        }

        // 2. Module not included in the company's plan → ask to upgrade
        var module = PlanModuleCatalog.FindByPath(path);
        if (module != null && !PlanModuleCatalog.IsAllowed(allowedModules, module))
        {
            string message = $"'{module.Label}' is not included in your {(sub?.PlanName ?? "current plan")}. Please upgrade your plan to use it.";

            if (path.StartsWith("/api/"))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsync(System.Text.Json.JsonSerializer.Serialize(new
                {
                    success = false,
                    upgradeRequired = true,
                    module = module.Key,
                    moduleName = module.Label,
                    message
                }));
                return;
            }

            context.Response.Redirect("/Subscription?upgrade=" + Uri.EscapeDataString(module.Key));
            return;
        }

        await _next(context);
    }
}
