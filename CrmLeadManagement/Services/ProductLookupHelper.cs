using System.Security.Cryptography;
using CrmLeadManagement.Models;
using CrmLeadManagement.Security;
using Microsoft.EntityFrameworkCore;

namespace CrmLeadManagement.Services;

/// <summary>
/// Shared lookup, validation, tax resolution, and share helpers for Portfolio Products.
/// Keeps MVC and REST API controllers consistent without duplicating logic.
/// </summary>
public static class ProductLookupHelper
{
    public static readonly string[] AllowedTaxTypes = { "CGST", "IGST", "SGST" };

    public static bool IsAllowedTaxType(string? taxType) =>
        !string.IsNullOrWhiteSpace(taxType) &&
        AllowedTaxTypes.Contains(taxType.Trim(), StringComparer.OrdinalIgnoreCase);

    public static string GenerateShareToken() =>
        Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();

    public static DateTime NormalizeProductDate(DateTime? date)
    {
        var effective = (date ?? DateTime.Today).Date;
        return DateTime.SpecifyKind(effective, DateTimeKind.Utc);
    }

    public static decimal ComputeTaxAmount(decimal price, decimal taxRate) =>
        Math.Round(price * taxRate / 100m, 2, MidpointRounding.AwayFromZero);

    public static decimal ComputeTotalPrice(decimal price, decimal taxRate) =>
        price + ComputeTaxAmount(price, taxRate);

    /// <summary>
    /// Returns dynamic categories from ProductCategoryOptions plus existing categories
    /// used across Products, PortfolioServices, and IndustryDemoLinks.
    /// </summary>
    public static async Task<IReadOnlyList<string>> GetDynamicCategoriesAsync(AppDbContext db, UserRoleEntry? user)
    {
        var isSuperAdmin = PermissionChecker.IsSuperAdmin(user);
        var adminId = isSuperAdmin ? null : user?.GetEffectiveAdminId();

        var optionQuery = db.ProductCategoryOptions.AsNoTracking();
        if (!isSuperAdmin)
        {
            optionQuery = adminId.HasValue
                ? optionQuery.Where(c => c.AdminId == null || c.AdminId == adminId.Value)
                : optionQuery.Where(c => c.AdminId == null);
        }

        var optionNames = await optionQuery
            .Select(c => c.Name)
            .ToListAsync();

        var existingProductCats = await ProductDataScope.Products(db, user)
            .AsNoTracking()
            .Where(p => p.Category != null && p.Category != "")
            .Select(p => p.Category!)
            .Distinct()
            .ToListAsync();

        var serviceCats = await ProductDataScope.Services(db, user)
            .AsNoTracking()
            .Where(s => s.Category != null && s.Category != "" && s.Category != "Other")
            .Select(s => s.Category)
            .Distinct()
            .ToListAsync();

        var industryCats = await ProductDataScope.IndustryLinks(db, user)
            .AsNoTracking()
            .Where(l => l.Category != null && l.Category != "")
            .Select(l => l.Category)
            .Distinct()
            .ToListAsync();

        return optionNames
            .Concat(existingProductCats)
            .Concat(serviceCats)
            .Concat(industryCats)
            .Select(c => c?.Trim() ?? "")
            .Where(c => c.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(c => c, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Saves a dynamic category option if not already present (case-insensitive within scope)
    /// and returns the canonical saved category name.
    /// </summary>
    public static async Task<string?> EnsureCategoryAsync(AppDbContext db, UserRoleEntry? user, string? rawCategory)
    {
        var name = rawCategory?.Trim();
        if (string.IsNullOrWhiteSpace(name)) return null;
        if (name.Length > 200) name = name[..200];

        var isSuperAdmin = PermissionChecker.IsSuperAdmin(user);
        var adminId = isSuperAdmin ? null : user?.GetEffectiveAdminId();
        var lower = name.ToLower();

        var existing = await db.ProductCategoryOptions
            .AsNoTracking()
            .FirstOrDefaultAsync(c =>
                c.Name.ToLower() == lower &&
                (c.AdminId == null || (adminId.HasValue && c.AdminId == adminId.Value)));

        if (existing != null) return existing.Name;

        db.ProductCategoryOptions.Add(new ProductCategoryOption
        {
            AdminId = adminId,
            Name = name,
            CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        return name;
    }

    /// <summary>
    /// Returns active dynamic taxes from Settings -> TaxMaster filtered strictly
    /// to the 3 allowed tax types: CGST, IGST, and SGST.
    /// </summary>
    public static async Task<IReadOnlyList<TaxMaster>> GetDynamicProductTaxesAsync(AppDbContext db, UserRoleEntry? user)
    {
        var isSuperAdmin = PermissionChecker.IsSuperAdmin(user);
        var adminId = isSuperAdmin ? null : user?.GetEffectiveAdminId();

        var query = db.TaxMasters
            .AsNoTracking()
            .Where(t => t.Status == "Active" &&
                        (t.TaxType == "CGST" || t.TaxType == "IGST" || t.TaxType == "SGST"));

        if (!isSuperAdmin)
        {
            query = adminId.HasValue
                ? query.Where(t => t.AdminId == null || t.AdminId == adminId.Value)
                : query.Where(t => t.AdminId == null);
        }

        return await query
            .OrderBy(t => t.TaxType == "CGST" ? 0 : (t.TaxType == "IGST" ? 1 : 2))
            .ThenByDescending(t => t.TaxRate)
            .ThenBy(t => t.TaxName)
            .ToListAsync();
    }

    /// <summary>
    /// Resolves tax fields dynamically from TaxMasters while enforcing that only CGST, IGST, or SGST are accepted.
    /// </summary>
    public static async Task<(bool Success, string? ErrorMessage, TaxMaster? Tax)> ResolveProductTaxAsync(
        AppDbContext db,
        UserRoleEntry? user,
        int? taxId,
        string? taxType,
        decimal? taxRate)
    {
        if (!taxId.HasValue && string.IsNullOrWhiteSpace(taxType))
        {
            return (true, null, null);
        }

        var availableTaxes = await GetDynamicProductTaxesAsync(db, user);

        if (taxId.HasValue && taxId.Value > 0)
        {
            var matchedById = availableTaxes.FirstOrDefault(t => t.Id == taxId.Value)
                ?? await db.TaxMasters.AsNoTracking().FirstOrDefaultAsync(t => t.Id == taxId.Value);

            if (matchedById == null)
            {
                return (false, "Selected tax configuration was not found.", null);
            }

            if (!IsAllowedTaxType(matchedById.TaxType))
            {
                return (false, "Only CGST, IGST, and SGST tax types are supported for products.", null);
            }

            return (true, null, matchedById);
        }

        var normalizedType = taxType?.Trim().ToUpperInvariant();
        if (!IsAllowedTaxType(normalizedType))
        {
            return (false, "Invalid tax type. Only CGST, IGST, and SGST are allowed.", null);
        }

        TaxMaster? matched = taxRate.HasValue
            ? availableTaxes.FirstOrDefault(t =>
                string.Equals(t.TaxType, normalizedType, StringComparison.OrdinalIgnoreCase) &&
                t.TaxRate == taxRate.Value)
            : availableTaxes.FirstOrDefault(t =>
                string.Equals(t.TaxType, normalizedType, StringComparison.OrdinalIgnoreCase));

        if (matched == null)
        {
            return (false, $"No active {normalizedType} configuration matching that rate was found in Tax Master.", null);
        }

        return (true, null, matched);
    }

    public static void ApplyTax(Product product, TaxMaster? tax)
    {
        if (tax == null)
        {
            product.TaxId = null;
            product.TaxName = null;
            product.TaxType = null;
            product.TaxRate = 0m;
            return;
        }

        product.TaxId = tax.Id;
        product.TaxName = tax.TaxName;
        product.TaxType = tax.TaxType.Trim().ToUpperInvariant();
        product.TaxRate = tax.TaxRate;
    }
}
