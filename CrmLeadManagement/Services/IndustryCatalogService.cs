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

    /// <summary>Adds the sample categories and products once for this user's catalog.</summary>
    public static async Task EnsureSeededAsync(AppDbContext db, UserRoleEntry? user, ILogger logger)
    {
        if (!TryGetOwner(user, out var adminId)) return;
        var ownerKey = adminId ?? 0;

        if (await db.IndustryCatalogSeeds.AnyAsync(s => s.OwnerKey == ownerKey)) return;

        db.IndustryCatalogSeeds.Add(new IndustryCatalogSeed { OwnerKey = ownerKey, SeededAt = DateTime.UtcNow });

        // Only add samples to an empty catalog; never duplicate the user's own data.
        var hasData = adminId.HasValue
            ? await db.IndustryCategories.AnyAsync(c => c.AdminId == adminId.Value)
            : await db.IndustryCategories.AnyAsync(c => c.AdminId == null);

        if (!hasData)
        {
            var now = DateTime.UtcNow;
            var order = 1;
            foreach (var sample in IndustryCatalogDefaults.Samples)
            {
                var category = new IndustryCategory
                {
                    AdminId = adminId,
                    Name = sample.Name,
                    Icon = sample.Icon,
                    ShortDescription = sample.Short,
                    IsActive = true,
                    SortOrder = order++,
                    CreatedAt = now,
                    UpdatedAt = now
                };

                var productOrder = 1;
                foreach (var p in sample.Products)
                {
                    category.Products.Add(new IndustryProduct
                    {
                        AdminId = adminId,
                        Name = p.Name,
                        ProductType = p.Type,
                        ShortDescription = p.Short,
                        FullDescription = $"{p.Name} is a ready-to-customise {p.Type.ToLowerInvariant()} for the {sample.Name.ToLowerInvariant()} industry. {p.Short} Sample entry: edit the details, URLs and prices to match your offer.",
                        Features = p.Features,
                        Modules = p.Modules,
                        Technologies = p.Tech,
                        Platforms = p.Platforms,
                        DevelopmentPrice = p.Dev,
                        MonthlyMaintenancePrice = p.Monthly,
                        YearlyMaintenancePrice = p.Yearly,
                        PricingType = p.Pricing,
                        Status = "Active",
                        SortOrder = productOrder++,
                        CreatedAt = now,
                        UpdatedAt = now
                    });
                }

                db.IndustryCategories.Add(category);
            }
        }

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
        {
            // Another request seeded at the same moment (unique OwnerKey) - safe to ignore.
            logger.LogInformation(ex, "Industry catalog sample data already added for owner {OwnerKey}", ownerKey);
            db.ChangeTracker.Clear();
        }
    }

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
