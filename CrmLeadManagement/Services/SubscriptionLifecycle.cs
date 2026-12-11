using CrmLeadManagement.Models;
using Microsoft.EntityFrameworkCore;

namespace CrmLeadManagement.Services;

/// <summary>
/// Single place for the subscription rules used by Razorpay payments, bank-transfer approval,
/// Super Admin changes and free trials, so every path behaves the same way:
///  • Plan limits (users / leads / projects) always come from the plan saved in Super Admin → Plans &amp; Pricing.
///  • Paying while a paid plan is still running carries the remaining days over to the new plan.
///  • A free trial can be started only once per company (it may switch plan during the trial,
///    but the trial end date never moves forward) and never replaces a running paid plan.
/// </summary>
public static class SubscriptionLifecycle
{
    public const string StatusTrial = "Trial";
    public const string StatusActive = "Active";
    public const string StatusExpired = "Expired";
    public const string StatusSuspended = "Suspended";
    public const string StatusCancelled = "Cancelled";

    /// <summary>True when the company is on a paid (or Super Admin granted) plan that has not ended yet.</summary>
    public static bool IsPaidActive(CompanySubscription? sub, DateTime nowUtc) =>
        sub != null &&
        string.Equals(sub.Status, StatusActive, StringComparison.OrdinalIgnoreCase) &&
        sub.EndDate > nowUtc;

    /// <summary>True when the company is inside a trial that has not ended yet.</summary>
    public static bool IsRunningTrial(CompanySubscription? sub, DateTime nowUtc) =>
        sub != null &&
        string.Equals(sub.Status, StatusTrial, StringComparison.OrdinalIgnoreCase) &&
        sub.EndDate > nowUtc;

    /// <summary>True when the company must not use the CRM (plan ended, suspended or cancelled).</summary>
    public static bool IsBlocked(CompanySubscription? sub, DateTime nowUtc)
    {
        if (sub == null) return false;
        if (string.Equals(sub.Status, StatusExpired, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(sub.Status, StatusSuspended, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(sub.Status, StatusCancelled, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        return nowUtc > sub.EndDate;
    }

    /// <summary>
    /// End date for a new paid period. If a paid plan is still running, its remaining days are kept
    /// (the new period starts from the current end date), otherwise it starts today.
    /// </summary>
    public static DateTime NextPaidEndDate(CompanySubscription? sub, bool yearly, DateTime nowUtc)
    {
        var baseDate = IsPaidActive(sub, nowUtc) ? sub!.EndDate : nowUtc;
        return yearly ? baseDate.AddYears(1) : baseDate.AddMonths(1);
    }

    /// <summary>Copies the plan and its limits onto the company subscription.</summary>
    public static void ApplyPlan(CompanySubscription sub, SaaSSubscriptionPlan plan)
    {
        sub.PlanId = plan.Id;
        sub.PlanName = plan.Name;
        sub.PlanPrice = plan.Price;
        sub.MaxUsers = plan.MaxTeamMembers > 0 ? plan.MaxTeamMembers : 1;
        sub.MaxLeads = plan.MaxLeads > 0 ? plan.MaxLeads : 1;
        sub.MaxProjects = plan.MaxProjects > 0 ? plan.MaxProjects : 1;
    }

    /// <summary>
    /// Starts (or switches) a free trial. Rules:
    ///  • no subscription yet → new trial for the plan's trial days;
    ///  • already inside a running trial → switch to this plan's limits, keep the same end date;
    ///  • anything else (trial already used, paid plan running or ended) → refused.
    /// Does not call SaveChanges.
    /// </summary>
    public static async Task<(bool Success, string Message, CompanySubscription? Subscription)> StartTrialAsync(
        AppDbContext db, int adminId, SaaSSubscriptionPlan plan)
    {
        var nowUtc = DateTime.UtcNow;
        var sub = await db.CompanySubscriptions.FirstOrDefaultAsync(s => s.AdminId == adminId);

        if (IsPaidActive(sub, nowUtc))
        {
            return (false, $"Your paid plan '{sub!.PlanName}' is active until {sub.EndDate:dd MMM yyyy}. A free trial cannot replace a paid plan.", sub);
        }

        if (sub != null && !IsRunningTrial(sub, nowUtc))
        {
            return (false, "The free trial has already been used for this company. Please choose a paid plan to continue.", sub);
        }

        if (sub == null)
        {
            var settings = await db.PlatformSettings.AsNoTracking().FirstOrDefaultAsync();
            int trialDays = plan.TrialDays > 0
                ? plan.TrialDays
                : (settings != null && settings.DefaultTrialDays > 0 ? settings.DefaultTrialDays : 7);

            sub = new CompanySubscription
            {
                AdminId = adminId,
                Status = StatusTrial,
                StartDate = nowUtc,
                EndDate = nowUtc.AddDays(trialDays),
                AmountPaid = 0m,
                PaymentMethod = "Free Trial",
                PaymentStatus = "Pending"
            };
            ApplyPlan(sub, plan);
            sub.Notes = $"Started {trialDays}-day free trial of {plan.Name} on {nowUtc:dd MMM yyyy}.";
            db.CompanySubscriptions.Add(sub);
            return (true, $"Your {trialDays}-day free trial of '{plan.Name}' has started. It is valid until {sub.EndDate:dd MMM yyyy}.", sub);
        }

        // Running trial: switch the plan being tried, but never extend the trial.
        ApplyPlan(sub, plan);
        sub.Notes = $"Trial switched to {plan.Name} on {nowUtc:dd MMM yyyy}. Trial still ends on {sub.EndDate:dd MMM yyyy}.";
        return (true, $"Your trial now uses '{plan.Name}'. It still ends on {sub.EndDate:dd MMM yyyy}.", sub);
    }

    /// <summary>
    /// When a plan's users / leads / projects limits change, companies currently on that plan get the new
    /// limits too – but only where their value still equals the old plan value (custom limits set by
    /// Super Admin for one company are kept). Does not call SaveChanges. Returns the companies updated.
    /// </summary>
    public static async Task<int> SyncPlanLimitsToCompaniesAsync(AppDbContext db, SaaSSubscriptionPlan plan, int oldUsers, int oldLeads, int oldProjects)
    {
        if (plan.Id <= 0) return 0;
        if (plan.MaxTeamMembers == oldUsers && plan.MaxLeads == oldLeads && plan.MaxProjects == oldProjects) return 0;

        var subs = await db.CompanySubscriptions.Where(s => s.PlanId == plan.Id).ToListAsync();
        int changed = 0;
        foreach (var sub in subs)
        {
            bool touched = false;
            if (sub.MaxUsers == oldUsers && oldUsers != plan.MaxTeamMembers) { sub.MaxUsers = plan.MaxTeamMembers; touched = true; }
            if (sub.MaxLeads == oldLeads && oldLeads != plan.MaxLeads) { sub.MaxLeads = plan.MaxLeads; touched = true; }
            if (sub.MaxProjects == oldProjects && oldProjects != plan.MaxProjects) { sub.MaxProjects = plan.MaxProjects; touched = true; }
            if (touched) changed++;
        }
        return changed;
    }
}
