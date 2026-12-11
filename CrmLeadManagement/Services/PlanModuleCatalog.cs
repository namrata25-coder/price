using System.Text.RegularExpressions;

namespace CrmLeadManagement.Services;

/// <summary>
/// One switchable feature of a subscription plan (Super Admin → Plans &amp; Pricing → "Modules in this plan").
/// Lead management, team and settings are always included and are not listed here.
/// </summary>
public sealed class PlanModule
{
    public string Key { get; init; } = "";
    public string Label { get; init; } = "";
    public string Description { get; init; } = "";

    /// <summary>Module names used by Roles &amp; Permissions / sidebar (canViewModule) that belong to this feature.</summary>
    public string[] PermissionModules { get; init; } = Array.Empty<string>();

    /// <summary>Whole controllers: matches "/x" and "/x/...".</summary>
    public string[] Segments { get; init; } = Array.Empty<string>();

    /// <summary>Path prefixes matched as-is (e.g. "/finance/estimation" also matches "/finance/estimationlist").</summary>
    public string[] Prefixes { get; init; } = Array.Empty<string>();

    /// <summary>Regular expressions for routes with ids (e.g. /api/leads/{id}/proposals).</summary>
    public Regex[] Patterns { get; init; } = Array.Empty<Regex>();

    /// <summary>Paths under the segments/prefixes above that are NOT part of this feature.</summary>
    public string[] Excludes { get; init; } = Array.Empty<string>();

    public bool MatchesPath(string lowerPath)
    {
        foreach (var ex in Excludes)
            if (lowerPath.StartsWith(ex, StringComparison.Ordinal)) return false;

        foreach (var seg in Segments)
            if (lowerPath == seg || lowerPath.StartsWith(seg + "/", StringComparison.Ordinal)) return true;

        foreach (var prefix in Prefixes)
            if (lowerPath.StartsWith(prefix, StringComparison.Ordinal)) return true;

        foreach (var rx in Patterns)
            if (rx.IsMatch(lowerPath)) return true;

        return false;
    }
}

/// <summary>
/// Catalogue of plan features and helpers to read/write a plan's AllowedModules value.
/// AllowedModules storage: null / "" = every module (default, backwards compatible),
/// "none" = only the always-included core, otherwise a comma separated list of keys.
/// </summary>
public static class PlanModuleCatalog
{
    public const string HttpContextItemKey = "PlanAllowedModules";
    public const string NoneValue = "none";

    private static Regex Rx(string pattern) => new(pattern, RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static readonly IReadOnlyList<PlanModule> All = new List<PlanModule>
    {
        new()
        {
            Key = "estimation_quotation",
            Label = "Quotations & Estimations",
            Description = "Estimation and Quotation lists, lead finance tab and their APIs",
            PermissionModules = new[] { "Estimation", "Quotation" },
            Prefixes = new[]
            {
                "/finance/estimation", "/finance/deleteestimation",
                "/finance/quotation", "/finance/deletequotation",
                "/lead/saveestimation", "/lead/deleteestimation",
                "/lead/savequotation", "/lead/deletequotation",
            },
            Segments = new[] { "/api/v1/app/estimations", "/api/v1/app/quotations" },
            Patterns = new[] { Rx(@"^/api/leads/[^/]+/(estimations|quotations)(/|$)") },
        },
        new()
        {
            Key = "proposal",
            Label = "Proposal Management",
            Description = "Proposal list, lead proposals and their APIs",
            PermissionModules = new[] { "Proposal" },
            Prefixes = new[] { "/finance/proposal", "/finance/deleteproposal", "/lead/saveproposal", "/lead/deleteproposal" },
            Segments = new[] { "/api/v1/app/proposals" },
            Patterns = new[] { Rx(@"^/api/leads/[^/]+/proposals(/|$)") },
        },
        new()
        {
            Key = "invoice",
            Label = "GST Invoices & Payments",
            Description = "Invoices, recurring invoices and payments",
            PermissionModules = new[] { "Invoice", "Payment" },
            Prefixes = new[] { "/finance/invoice", "/finance/payment", "/finance/recurringinvoice" },
            Segments = new[] { "/api/invoices", "/api/payments", "/api/recurring-invoices" },
        },
        new()
        {
            Key = "portfolio",
            Label = "Portfolio (Product & Service)",
            // Industry stays in every plan: its categories feed the Company Category field of the lead form.
            Description = "Product and Service pages and APIs",
            PermissionModules = new[] { "Product", "Service", "Portfolio" },
            Segments = new[]
            {
                "/product", "/service",
                "/api/products", "/api/services",
                "/api/v1/app/products", "/api/v1/app/services",
            },
        },
        new()
        {
            Key = "reports",
            Label = "Reports & Analytics",
            Description = "Work reports",
            PermissionModules = new[] { "Report", "Reports" },
            Prefixes = new[] { "/work/reports", "/api/work/reports", "/api/v1/app/work/reports" },
        },
        new()
        {
            Key = "projects",
            Label = "Projects, Milestones, Tasks & Files",
            Description = "Projects, milestones, tasks, timesheets, notes and files",
            PermissionModules = new[] { "Project", "Milestone", "Task", "Timesheet", "Note", "File" },
            Segments = new[]
            {
                "/work",
                "/api/projects", "/api/milestones", "/api/tasks", "/api/work",
                "/api/v1/app/projects", "/api/v1/app/milestones", "/api/v1/app/work",
            },
            // Team members live under /Work but are part of Team, not Projects; reports have their own switch.
            Excludes = new[]
            {
                "/work/members", "/work/savemember", "/work/deletemember", "/work/saveusersetup",
                "/work/reports", "/api/work/reports", "/api/v1/app/work/reports",
            },
        },
        new()
        {
            Key = "hr",
            Label = "HR (Leaves, Attendance, Shift Roster, Holiday)",
            Description = "HR module",
            PermissionModules = new[] { "HR", "Leaves", "Leave", "Attendance", "Shift Roster", "Holiday", "Appreciation" },
            Segments = new[] { "/hr" },
        },
        new()
        {
            Key = "payroll",
            Label = "Payroll & Overtime",
            Description = "Payroll, salaries, payroll expenses and overtime requests",
            PermissionModules = new[] { "Payroll", "Overtime Request", "Overtime" },
            Segments = new[] { "/payroll" },
        },
    };

    public static PlanModule? FindByKey(string? key) =>
        All.FirstOrDefault(m => string.Equals(m.Key, key, StringComparison.OrdinalIgnoreCase));

    /// <summary>Plan feature that a request path belongs to, or null for always-included pages.</summary>
    public static PlanModule? FindByPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        var lower = path.ToLowerInvariant().TrimEnd('/');
        // "reports" is listed before "projects" so the more specific rule wins.
        return All.FirstOrDefault(m => m.MatchesPath(lower));
    }

    /// <summary>Plan feature that a Roles &amp; Permissions module name belongs to, or null.</summary>
    public static PlanModule? FindByPermissionModule(string? moduleName)
    {
        if (string.IsNullOrWhiteSpace(moduleName)) return null;
        return All.FirstOrDefault(m => m.PermissionModules.Contains(moduleName.Trim(), StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>Allowed keys of a plan, or null when every module is allowed.</summary>
    public static HashSet<string>? ParseAllowed(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored)) return null;
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (string.Equals(stored.Trim(), NoneValue, StringComparison.OrdinalIgnoreCase)) return set;

        foreach (var part in stored.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (FindByKey(part) is { } m) set.Add(m.Key);
        }
        return set;
    }

    /// <summary>Value to store for the ticked keys (all ticked → "" = everything, nothing ticked → "none").</summary>
    public static string Serialize(IEnumerable<string>? selectedKeys)
    {
        var keys = (selectedKeys ?? Enumerable.Empty<string>())
            .Select(k => FindByKey(k)?.Key)
            .Where(k => k != null)
            .Select(k => k!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (keys.Count == 0) return NoneValue;
        if (All.All(m => keys.Contains(m.Key, StringComparer.OrdinalIgnoreCase))) return "";
        return string.Join(",", All.Where(m => keys.Contains(m.Key, StringComparer.OrdinalIgnoreCase)).Select(m => m.Key));
    }

    public static bool IsAllowed(HashSet<string>? allowed, PlanModule module) =>
        allowed == null || allowed.Contains(module.Key);

    /// <summary>Labels of the modules a plan includes (for display).</summary>
    public static List<string> IncludedLabels(string? stored)
    {
        var allowed = ParseAllowed(stored);
        return All.Where(m => IsAllowed(allowed, m)).Select(m => m.Label).ToList();
    }
}
