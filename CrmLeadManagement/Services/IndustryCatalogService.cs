using CrmLeadManagement.Models;
using CrmLeadManagement.Security;
using Microsoft.EntityFrameworkCore;

namespace CrmLeadManagement.Services;

/// <summary>
/// Scope and sample data for the dynamic Industry catalog.
/// Each company has its own catalog (AdminId = company); the Super Admin works on
/// the platform catalog (AdminId = null). Sample categories/products are added
/// once per catalog the first time it is opened, and are fully editable.
/// </summary>
public static class IndustryCatalogService
{
    /// <summary>Returns the catalog owner for the user, or false when the user has no catalog.</summary>
    public static bool TryGetOwner(UserRoleEntry? user, out int? adminId)
    {
        adminId = null;
        if (user == null) return false;
        if (PermissionChecker.IsSuperAdmin(user)) return true;   // platform catalog (null)

        adminId = user.GetEffectiveAdminId();
        return adminId.HasValue;
    }

    public static IQueryable<IndustryCategory> Categories(AppDbContext db, UserRoleEntry? user)
    {
        if (!TryGetOwner(user, out var adminId)) return db.IndustryCategories.Where(_ => false);
        return adminId.HasValue
            ? db.IndustryCategories.Where(c => c.AdminId == adminId.Value)
            : db.IndustryCategories.Where(c => c.AdminId == null);
    }

    public static IQueryable<IndustryProduct> Products(AppDbContext db, UserRoleEntry? user)
    {
        if (!TryGetOwner(user, out var adminId)) return db.IndustryProducts.Where(_ => false);
        return adminId.HasValue
            ? db.IndustryProducts.Where(p => p.AdminId == adminId.Value)
            : db.IndustryProducts.Where(p => p.AdminId == null);
    }

    /// <summary>
    /// Sample catalog seeding is switched off: the Industry page starts empty and shows only what the
    /// company adds itself (plus its Portfolio products/services whose Category matches the industry).
    /// Already-added sample rows are not touched – they can be deleted from the Industry page.
    /// Kept (as a no-op) because the Industry page and APIs still call it.
    /// </summary>
    public static Task EnsureSeededAsync(AppDbContext db, UserRoleEntry? user, ILogger logger) => Task.CompletedTask;

    public static List<string> SplitLines(string? text) =>
        string.IsNullOrWhiteSpace(text)
            ? new List<string>()
            : text.Split('\n').Select(l => l.Trim().TrimStart('-', '•', '*').Trim()).Where(l => l.Length > 0).ToList();

    public static List<string> SplitComma(string? text) =>
        string.IsNullOrWhiteSpace(text)
            ? new List<string>()
            : text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
}
