using System.Security.Claims;
using CrmLeadManagement.Models;
using CrmLeadManagement.Security;

namespace CrmLeadManagement.Services;

/// <summary>
/// Company Category -> Sub-Category lookups used by the Add/Edit Lead form (web) and by
/// /api/leads/company-categories (mobile / token clients). Categories come from the
/// Industry catalog; sub-categories come only from CompanySubCategoryOptions (added manually),
/// scoped per Admin. No hard-coded defaults.
/// </summary>
public static class CompanyCategoryService
{
    private static int? ScopeAdminId(ClaimsPrincipal? principal, UserRoleEntry? currentUser) =>
        PermissionChecker.IsSuperAdmin(principal, currentUser) ? null : currentUser?.GetEffectiveAdminId();

    private static IQueryable<CompanySubCategoryOption> ScopedSubs(AppDbContext db, int? adminId) =>
        adminId.HasValue
            ? db.CompanySubCategoryOptions.Where(s => s.AdminId == adminId.Value)
            : db.CompanySubCategoryOptions.Where(s => s.AdminId == null);

    /// <summary>
    /// Returns { "Category": ["Sub1", "Sub2"] } built only from the database:
    /// categories = active Industry catalog categories of this company,
    /// sub-categories = rows in CompanySubCategoryOptions added manually for this company.
    /// Nothing is hard-coded or auto-seeded here.
    /// </summary>
    public static Dictionary<string, List<string>> GetMap(AppDbContext db, ClaimsPrincipal? principal, UserRoleEntry? currentUser)
    {
        var map = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        var categoryNames = IndustryCatalogService.Categories(db, currentUser)
            .Where(c => c.IsActive && !string.IsNullOrWhiteSpace(c.Name))
            .OrderBy(c => c.SortOrder)
            .ThenBy(c => c.Name)
            .Select(c => c.Name.Trim())
            .Distinct()
            .ToList();

        foreach (var catName in categoryNames)
        {
            if (!map.ContainsKey(catName))
                map[catName] = new List<string>();
        }

        var adminId = ScopeAdminId(principal, currentUser);
        var dbSubs = ScopedSubs(db, adminId)
            .OrderBy(s => s.SortOrder)
            .ThenBy(s => s.Name)
            .ToList();

        foreach (var sub in dbSubs)
        {
            var cat = (sub.CategoryName ?? "").Trim();
            var name = (sub.Name ?? "").Trim();
            if (string.IsNullOrWhiteSpace(cat) || string.IsNullOrWhiteSpace(name))
                continue;

            // Only show sub-categories whose category still exists (and is active) in the catalog.
            if (!map.TryGetValue(cat, out var list))
                continue;
            if (!list.Contains(name, StringComparer.OrdinalIgnoreCase))
                list.Add(name);
        }

        return map;
    }

    /// <summary>Sub-categories of one category (empty list if the category is unknown or blank).</summary>
    public static List<string> GetSubCategories(AppDbContext db, ClaimsPrincipal? principal, UserRoleEntry? currentUser, string? category)
    {
        if (string.IsNullOrWhiteSpace(category)) return new List<string>();
        var map = GetMap(db, principal, currentUser);
        return map.TryGetValue(category.Trim(), out var subs) ? subs : new List<string>();
    }

    /// <summary>
    /// Adds a sub-category under a category for the current Admin (no-op if it already exists).
    /// Returns the stored name and the category's updated sub-category list, or an error message.
    /// </summary>
    public static async Task<(string? Error, string SubCategoryName, List<string> SubCategories)> AddSubCategoryAsync(
        AppDbContext db, ClaimsPrincipal? principal, UserRoleEntry? currentUser, string? categoryName, string? subCategoryName)
    {
        var category = (categoryName ?? "").Trim();
        var sub = (subCategoryName ?? "").Trim();
        if (string.IsNullOrWhiteSpace(category) || string.IsNullOrWhiteSpace(sub))
            return ("Company category and sub-category name are required.", sub, new List<string>());
        if (sub.Length > 200)
            return ("Sub-category name must be 200 characters or less.", sub, new List<string>());

        var map = GetMap(db, principal, currentUser);
        var matchedCategory = map.Keys.FirstOrDefault(k => string.Equals(k, category, StringComparison.OrdinalIgnoreCase));
        if (matchedCategory is null)
            return ($"Company category '{category}' not found. Add it in the Industry catalog first.", sub, new List<string>());
        category = matchedCategory;

        var adminId = ScopeAdminId(principal, currentUser);
        var scoped = ScopedSubs(db, adminId).AsEnumerable().ToList();

        var exists = scoped.Any(s =>
            string.Equals(s.CategoryName?.Trim(), category, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(s.Name?.Trim(), sub, StringComparison.OrdinalIgnoreCase));

        if (!exists)
        {
            var nextSort = scoped
                .Where(s => string.Equals(s.CategoryName?.Trim(), category, StringComparison.OrdinalIgnoreCase))
                .Select(s => s.SortOrder)
                .DefaultIfEmpty(0)
                .Max() + 1;

            db.CompanySubCategoryOptions.Add(new CompanySubCategoryOption
            {
                AdminId = adminId,
                CategoryName = category,
                Name = sub,
                SortOrder = nextSort,
                CreatedAt = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }

        var subs = GetSubCategories(db, principal, currentUser, category);
        var matched = subs.FirstOrDefault(s => string.Equals(s, sub, StringComparison.OrdinalIgnoreCase)) ?? sub;
        return (null, matched, subs);
    }
}
