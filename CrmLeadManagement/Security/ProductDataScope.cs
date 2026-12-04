using CrmLeadManagement.Models;

namespace CrmLeadManagement.Security;

/// <summary>
/// Data scoping for Portfolio Management (Products, Services, Industry demo links).
///
/// Records created by the Super Admin are stored with AdminId = null and act as a
/// shared/global catalog. Tenant users must be able to SEE those records in their
/// panel, alongside their own company's records — but they may only EDIT or DELETE
/// records that belong to their own company.
///
///   Visible*  → read scope  (own company + global Super Admin records)
///   Editable* → write scope (own company only; Super Admin can edit everything)
/// </summary>
public static class ProductDataScope
{
    // ── Products ──────────────────────────────────────────────

    /// <summary>Products the user can view (own company + global).</summary>
    public static IQueryable<Product> Products(AppDbContext db, UserRoleEntry? user)
    {
        var query = db.Products.AsQueryable();
        if (user == null) return query.Where(_ => false);
        if (PermissionChecker.IsSuperAdmin(user)) return query;

        var adminId = user.GetEffectiveAdminId();
        return adminId.HasValue
            ? query.Where(p => p.AdminId == adminId.Value || p.AdminId == null)
            : query.Where(p => p.AdminId == null);
    }

    /// <summary>Products the user can edit or delete (own company only).</summary>
    public static IQueryable<Product> EditableProducts(AppDbContext db, UserRoleEntry? user)
    {
        var query = db.Products.AsQueryable();
        if (user == null) return query.Where(_ => false);
        if (PermissionChecker.IsSuperAdmin(user)) return query;

        var adminId = user.GetEffectiveAdminId();
        return adminId.HasValue
            ? query.Where(p => p.AdminId == adminId.Value)
            : query.Where(_ => false);
    }

    // ── Services ──────────────────────────────────────────────

    public static IQueryable<PortfolioService> Services(AppDbContext db, UserRoleEntry? user)
    {
        var query = db.PortfolioServices.AsQueryable();
        if (user == null) return query.Where(_ => false);
        if (PermissionChecker.IsSuperAdmin(user)) return query;

        var adminId = user.GetEffectiveAdminId();
        return adminId.HasValue
            ? query.Where(s => s.AdminId == adminId.Value || s.AdminId == null)
            : query.Where(s => s.AdminId == null);
    }

    public static IQueryable<PortfolioService> EditableServices(AppDbContext db, UserRoleEntry? user)
    {
        var query = db.PortfolioServices.AsQueryable();
        if (user == null) return query.Where(_ => false);
        if (PermissionChecker.IsSuperAdmin(user)) return query;

        var adminId = user.GetEffectiveAdminId();
        return adminId.HasValue
            ? query.Where(s => s.AdminId == adminId.Value)
            : query.Where(_ => false);
    }

    // ── Service dropdown options ──────────────────────────────

    /// <summary>Dropdown options the user sees (own company + global).</summary>
    public static IQueryable<ServiceOption> ServiceOptions(AppDbContext db, UserRoleEntry? user)
    {
        var query = db.ServiceOptions.AsQueryable();
        if (user == null) return query.Where(_ => false);
        if (PermissionChecker.IsSuperAdmin(user)) return query.Where(o => o.AdminId == null);

        var adminId = user.GetEffectiveAdminId();
        return adminId.HasValue
            ? query.Where(o => o.AdminId == adminId.Value || o.AdminId == null)
            : query.Where(o => o.AdminId == null);
    }

    // ── Industry demo links ───────────────────────────────────

    public static IQueryable<IndustryDemoLink> IndustryLinks(AppDbContext db, UserRoleEntry? user)
    {
        var query = db.IndustryDemoLinks.AsQueryable();
        if (user == null) return query.Where(_ => false);
        if (PermissionChecker.IsSuperAdmin(user)) return query;

        var adminId = user.GetEffectiveAdminId();
        return adminId.HasValue
            ? query.Where(l => l.AdminId == adminId.Value || l.AdminId == null)
            : query.Where(l => l.AdminId == null);
    }

    public static IQueryable<IndustryDemoLink> EditableIndustryLinks(AppDbContext db, UserRoleEntry? user)
    {
        var query = db.IndustryDemoLinks.AsQueryable();
        if (user == null) return query.Where(_ => false);
        if (PermissionChecker.IsSuperAdmin(user)) return query;

        var adminId = user.GetEffectiveAdminId();
        return adminId.HasValue
            ? query.Where(l => l.AdminId == adminId.Value)
            : query.Where(_ => false);
    }

    /// <summary>True when the record belongs to the current user's company (or user is Super Admin).</summary>
    public static bool CanModify(UserRoleEntry? user, int? recordAdminId)
    {
        if (user == null) return false;
        if (PermissionChecker.IsSuperAdmin(user)) return true;
        var adminId = user.GetEffectiveAdminId();
        return adminId.HasValue && recordAdminId == adminId.Value;
    }
}
