using System.Security.Cryptography;
using System.Text.Json;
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

    public static decimal GetStartingPrice(Product product) =>
        GetProductPlans(product)
            .SelectMany(plan => plan.Pricings ?? new List<ProductPlanPricingItem>())
            .Where(pricing => pricing.Price.HasValue)
            .Select(pricing => pricing.Price!.Value)
            .DefaultIfEmpty(0m)
            .Min();

    /// <summary>
    /// Returns dynamic categories: the company's Industry categories (Portfolio → Industry) first –
    /// a product/service whose Category equals an Industry category name is shown inside that industry –
    /// plus ProductCategoryOptions and categories already used across Products, PortfolioServices
    /// and IndustryDemoLinks.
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

        var industryCategoryNames = await IndustryCatalogService.Categories(db, user)
            .AsNoTracking()
            .Where(c => c.IsActive && c.Name != "")
            .OrderBy(c => c.SortOrder).ThenBy(c => c.Name)
            .Select(c => c.Name)
            .ToListAsync();

        var industryCats = await ProductDataScope.IndustryLinks(db, user)
            .AsNoTracking()
            .Where(l => l.Category != null && l.Category != "")
            .Select(l => l.Category)
            .Distinct()
            .ToListAsync();

        return industryCategoryNames
            .Concat(optionNames)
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

    public static readonly string[] DefaultPlans = Array.Empty<string>();
    public static readonly string[] DefaultLicenseValidities = { "Monthly", "Yearly", "Lifetime" };
    public static readonly string[] DefaultServiceTypes = { "App", "Web", "Custom Software", "Both Web and App Service" };

    /// <summary>Returns user-created dynamic plan options (no pre-seeded defaults).</summary>
    public static async Task<IReadOnlyList<string>> GetDynamicPlansAsync(AppDbContext db, UserRoleEntry? user)
    {
        var isSuperAdmin = PermissionChecker.IsSuperAdmin(user);
        var adminId = isSuperAdmin ? null : user?.GetEffectiveAdminId();

        var optionQuery = db.ProductPlanOptions.AsNoTracking();
        optionQuery = isSuperAdmin
            ? optionQuery.Where(o => o.AdminId == null)
            : (adminId.HasValue
                ? optionQuery.Where(o => o.AdminId == adminId.Value)
                : optionQuery.Where(_ => false));

        var optionNames = await optionQuery.Select(o => o.Name).ToListAsync();
        var existing = await ProductDataScope.Products(db, user).AsNoTracking()
            .Where(p => p.PlanType != null && p.PlanType != "")
            .Select(p => p.PlanType!)
            .Distinct()
            .ToListAsync();

        return optionNames
            .Concat(existing)
            .Select(v => v?.Trim() ?? "")
            .Where(v => v.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static Task<string?> EnsurePlanAsync(AppDbContext db, UserRoleEntry? user, string? rawPlan) =>
        EnsureLookupOptionAsync<ProductPlanOption>(db, user, rawPlan, 100);

    public static List<ProductPlanDetailItem> GetProductPlans(Product product)
    {
        if (product.Plans != null && product.Plans.Count > 0)
        {
            return product.Plans
                .OrderBy(p => p.SortOrder)
                .ThenBy(p => p.Id)
                .Select(p => new ProductPlanDetailItem
                {
                    Id = p.Id,
                    PlanName = p.PlanName,
                    Description = p.Description,
                    Detail = p.Description,
                    IsSelected = true,
                    Pricings = (p.Pricings ?? new List<ProductPlanPricing>())
                        .OrderBy(pr => pr.SortOrder)
                        .ThenBy(pr => pr.Id)
                        .Select(pr => new ProductPlanPricingItem
                        {
                            Id = pr.Id,
                            Duration = pr.Duration,
                            Price = pr.Price
                        })
                        .ToList()
                })
                .ToList();
        }

        return ParsePlanDetails(product.PlanDetailsJson, product.PlanType);
    }

    public static List<ProductPlanDetailItem> ParsePlanDetails(string? planDetailsJson, string? fallbackPlanType = null)
    {
        var items = new List<ProductPlanDetailItem>();
        if (!string.IsNullOrWhiteSpace(planDetailsJson))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<List<ProductPlanDetailItem>>(
                    planDetailsJson,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (parsed != null)
                {
                    foreach (var entry in parsed)
                    {
                        var name = entry.PlanName?.Trim() ?? "";
                        var description = !string.IsNullOrWhiteSpace(entry.Description)
                            ? entry.Description.Replace("\r\n", "\n").Trim()
                            : (entry.Detail?.Replace("\r\n", "\n").Trim() ?? "");

                        if (string.IsNullOrWhiteSpace(description) && entry.DetailLines != null && entry.DetailLines.Count > 0)
                        {
                            description = string.Join("\n", entry.DetailLines
                                .Where(l => l.IsSelected && !string.IsNullOrWhiteSpace(l.Text))
                                .Select(l => l.Text.Trim()));
                        }

                        var pricings = (entry.Pricings ?? new List<ProductPlanPricingItem>())
                            .Select(pr => new ProductPlanPricingItem
                            {
                                Id = pr.Id,
                                Duration = pr.Duration?.Trim() ?? "",
                                Price = pr.Price
                            })
                            .ToList();

                        if (string.IsNullOrWhiteSpace(name) && string.IsNullOrWhiteSpace(description) && pricings.Count == 0)
                            continue;

                        items.Add(new ProductPlanDetailItem
                        {
                            Id = entry.Id,
                            PlanName = name,
                            Description = description,
                            Detail = description,
                            IsSelected = true,
                            Pricings = pricings
                        });
                    }
                }
            }
            catch
            {
                // Ignore malformed legacy JSON and fall back to PlanType
            }
        }

        if (items.Count == 0 && !string.IsNullOrWhiteSpace(fallbackPlanType))
        {
            foreach (var part in fallbackPlanType.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (!string.IsNullOrWhiteSpace(part))
                {
                    items.Add(new ProductPlanDetailItem
                    {
                        PlanName = part,
                        Description = "",
                        Detail = "",
                        IsSelected = true,
                        Pricings = new List<ProductPlanPricingItem>()
                    });
                }
            }
        }

        return items;
    }

    public static List<ProductPlanDetailItem> ResolveSubmittedPlans(
        IEnumerable<ProductPlanDetailItem>? planItems,
        string? planDetailsJson,
        string? fallbackPlanType = null)
    {
        var list = planItems?.Where(p => p != null && p.IsSelected).ToList() ?? new List<ProductPlanDetailItem>();
        if (list.Count == 0 && !string.IsNullOrWhiteSpace(planDetailsJson))
        {
            return ParsePlanDetails(planDetailsJson, null);
        }

        if (list.Count == 0 && !string.IsNullOrWhiteSpace(fallbackPlanType))
        {
            return ParsePlanDetails(null, fallbackPlanType);
        }

        return list.Select(item => new ProductPlanDetailItem
        {
            Id = item.Id,
            PlanName = item.PlanName?.Trim() ?? "",
            Description = !string.IsNullOrWhiteSpace(item.Description)
                ? item.Description.Replace("\r\n", "\n").Trim()
                : (item.Detail?.Replace("\r\n", "\n").Trim() ?? ""),
            IsSelected = true,
            Pricings = (item.Pricings ?? new List<ProductPlanPricingItem>())
                .Select(pr => new ProductPlanPricingItem
                {
                    Id = pr.Id,
                    Duration = pr.Duration?.Trim() ?? "",
                    Price = pr.Price
                })
                .ToList()
        }).ToList();
    }

    public static List<(string MemberName, string ErrorMessage)> ValidatePlanItems(
        IEnumerable<ProductPlanDetailItem>? planItems,
        string? planDetailsJson = null)
    {
        var errors = new List<(string MemberName, string ErrorMessage)>();
        var items = planItems?.ToList() ?? new List<ProductPlanDetailItem>();
        if (items.Count == 0 && !string.IsNullOrWhiteSpace(planDetailsJson))
        {
            try
            {
                items = JsonSerializer.Deserialize<List<ProductPlanDetailItem>>(
                    planDetailsJson,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new List<ProductPlanDetailItem>();
            }
            catch
            {
                errors.Add(("PlanDetailsJson", "PlanDetailsJson must be a valid JSON array."));
                return errors;
            }
        }

        var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < items.Count; i++)
        {
            var plan = items[i];
            if (plan == null || !plan.IsSelected) continue;

            var name = plan.PlanName?.Trim() ?? "";
            var description = !string.IsNullOrWhiteSpace(plan.Description)
                ? plan.Description.Trim()
                : (plan.Detail?.Trim() ?? "");

            if (string.IsNullOrWhiteSpace(name))
            {
                errors.Add(($"PlanItems[{i}].PlanName", $"Plan #{i + 1}: Plan name is required."));
            }
            else if (name.Length > 150)
            {
                errors.Add(($"PlanItems[{i}].PlanName", $"Plan #{i + 1}: Plan name can be at most 150 characters."));
            }
            else if (!seenNames.Add(name))
            {
                errors.Add(($"PlanItems[{i}].PlanName", $"Duplicate plan name '{name}' is not allowed."));
            }

            if (string.IsNullOrWhiteSpace(description))
            {
                errors.Add(($"PlanItems[{i}].Description", $"Plan #{i + 1}: Plan description is required."));
            }
            else if (description.Length > 2000)
            {
                errors.Add(($"PlanItems[{i}].Description", $"Plan #{i + 1}: Plan description can be at most 2000 characters."));
            }

            var pricings = plan.Pricings ?? new List<ProductPlanPricingItem>();
            if (pricings.Count == 0)
            {
                errors.Add(($"PlanItems[{i}].Pricings", $"Plan #{i + 1}: Add at least one duration & price option."));
                continue;
            }

            for (var j = 0; j < pricings.Count; j++)
            {
                var row = pricings[j];
                var duration = row?.Duration?.Trim() ?? "";
                if (string.IsNullOrWhiteSpace(duration))
                {
                    errors.Add(($"PlanItems[{i}].Pricings[{j}].Duration", $"Plan #{i + 1}, row #{j + 1}: Duration is required."));
                }
                else if (duration.Length > 100)
                {
                    errors.Add(($"PlanItems[{i}].Pricings[{j}].Duration", $"Plan #{i + 1}, row #{j + 1}: Duration can be at most 100 characters."));
                }

                if (row?.Price == null || row.Price.Value < 0)
                {
                    errors.Add(($"PlanItems[{i}].Pricings[{j}].Price", $"Plan #{i + 1}, row #{j + 1}: Price must be 0 or more."));
                }
            }
        }

        return errors;
    }

    public static async Task SyncProductPlansAsync(
        AppDbContext db,
        UserRoleEntry? user,
        Product product,
        IEnumerable<ProductPlanDetailItem>? planItems,
        string? planDetailsJson,
        string? fallbackPlanType)
    {
        var resolved = ResolveSubmittedPlans(planItems, planDetailsJson, fallbackPlanType);

        if (product.Plans != null && product.Plans.Count > 0)
        {
            db.ProductPlans.RemoveRange(product.Plans);
            product.Plans.Clear();
        }
        else if (product.Id > 0)
        {
            var existingPlans = await db.ProductPlans
                .Include(p => p.Pricings)
                .Where(p => p.ProductId == product.Id)
                .ToListAsync();
            if (existingPlans.Count > 0)
            {
                db.ProductPlans.RemoveRange(existingPlans);
            }
        }

        var normalizedSummary = new List<ProductPlanDetailItem>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < resolved.Count; i++)
        {
            var src = resolved[i];
            var rawName = src.PlanName?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(rawName)) continue;

            var canonical = await EnsurePlanAsync(db, user, rawName) ?? rawName;
            if (canonical.Length > 150) canonical = canonical[..150];
            if (!seen.Add(canonical)) continue;

            var description = !string.IsNullOrWhiteSpace(src.Description)
                ? src.Description.Replace("\r\n", "\n").Trim()
                : (src.Detail?.Replace("\r\n", "\n").Trim() ?? "");
            if (description.Length > 2000) description = description[..2000];

            var pricingEntities = new List<ProductPlanPricing>();
            var pricingDtos = new List<ProductPlanPricingItem>();
            var srcPricings = src.Pricings ?? new List<ProductPlanPricingItem>();

            for (var j = 0; j < srcPricings.Count; j++)
            {
                var pr = srcPricings[j];
                var duration = pr.Duration?.Trim() ?? "";
                if (string.IsNullOrWhiteSpace(duration) || pr.Price == null || pr.Price.Value < 0) continue;
                if (duration.Length > 100) duration = duration[..100];
                var roundedPrice = Math.Round(pr.Price.Value, 2, MidpointRounding.AwayFromZero);

                pricingEntities.Add(new ProductPlanPricing
                {
                    Duration = duration,
                    Price = roundedPrice,
                    SortOrder = pricingEntities.Count
                });
                pricingDtos.Add(new ProductPlanPricingItem
                {
                    Duration = duration,
                    Price = roundedPrice
                });
            }

            var entity = new ProductPlan
            {
                PlanName = canonical,
                Description = description,
                SortOrder = normalizedSummary.Count,
                Pricings = pricingEntities
            };
            product.Plans ??= new List<ProductPlan>();
            product.Plans.Add(entity);

            normalizedSummary.Add(new ProductPlanDetailItem
            {
                PlanName = canonical,
                Description = description,
                Detail = description,
                IsSelected = true,
                Pricings = pricingDtos
            });
        }

        if (normalizedSummary.Count == 0)
        {
            product.PlanType = null;
            product.PlanDetailsJson = null;
            return;
        }

        var joinedNames = string.Join(", ", normalizedSummary.Select(s => s.PlanName));
        product.PlanType = joinedNames.Length > 500 ? joinedNames[..500] : joinedNames;

        var json = JsonSerializer.Serialize(normalizedSummary.Select(s => new
        {
            s.PlanName,
            s.Description,
            s.Pricings
        }));
        product.PlanDetailsJson = json.Length <= 4000 ? json : null;
    }

    /// <summary>Returns dynamic license validity options (Monthly, Yearly, Lifetime + custom/existing).</summary>
    public static async Task<IReadOnlyList<string>> GetDynamicLicenseValiditiesAsync(AppDbContext db, UserRoleEntry? user)
    {
        var existing = await ProductDataScope.Products(db, user).AsNoTracking()
            .Where(p => p.LicenseValidity != null && p.LicenseValidity != "")
            .Select(p => p.LicenseValidity!)
            .Distinct()
            .ToListAsync();
        return await GetDynamicLookupOptionsAsync<ProductLicenseValidityOption>(db, user, DefaultLicenseValidities, existing);
    }

    public static Task<string?> EnsureLicenseValidityAsync(AppDbContext db, UserRoleEntry? user, string? rawValidity) =>
        EnsureLookupOptionAsync<ProductLicenseValidityOption>(db, user, rawValidity, 100);

    /// <summary>Returns dynamic service type options (App, Web, Custom Software, Both Web and App Service + custom/existing).</summary>
    public static async Task<IReadOnlyList<string>> GetDynamicServiceTypesAsync(AppDbContext db, UserRoleEntry? user)
    {
        var existing = await ProductDataScope.Products(db, user).AsNoTracking()
            .Where(p => p.ServiceType != null && p.ServiceType != "")
            .Select(p => p.ServiceType!)
            .Distinct()
            .ToListAsync();
        return await GetDynamicLookupOptionsAsync<ProductServiceTypeOption>(db, user, DefaultServiceTypes, existing);
    }

    public static Task<string?> EnsureServiceTypeAsync(AppDbContext db, UserRoleEntry? user, string? rawServiceType) =>
        EnsureLookupOptionAsync<ProductServiceTypeOption>(db, user, rawServiceType, 100);

    private static async Task<IReadOnlyList<string>> GetDynamicLookupOptionsAsync<TOption>(
        AppDbContext db,
        UserRoleEntry? user,
        IReadOnlyList<string> defaults,
        IReadOnlyList<string> existingProductValues)
        where TOption : class, ITenantLookupOption
    {
        var isSuperAdmin = PermissionChecker.IsSuperAdmin(user);
        var adminId = isSuperAdmin ? null : user?.GetEffectiveAdminId();

        var optionQuery = db.Set<TOption>().AsNoTracking();
        if (!isSuperAdmin)
        {
            optionQuery = adminId.HasValue
                ? optionQuery.Where(o => o.AdminId == null || o.AdminId == adminId.Value)
                : optionQuery.Where(o => o.AdminId == null);
        }

        var optionNames = await optionQuery.Select(o => o.Name).ToListAsync();

        return defaults
            .Concat(optionNames)
            .Concat(existingProductValues)
            .Select(v => v?.Trim() ?? "")
            .Where(v => v.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static async Task<string?> EnsureLookupOptionAsync<TOption>(
        AppDbContext db,
        UserRoleEntry? user,
        string? rawValue,
        int maxLength)
        where TOption : class, ITenantLookupOption, new()
    {
        var name = rawValue?.Trim();
        if (string.IsNullOrWhiteSpace(name)) return null;
        if (name.Length > maxLength) name = name[..maxLength];

        var isSuperAdmin = PermissionChecker.IsSuperAdmin(user);
        var adminId = isSuperAdmin ? null : user?.GetEffectiveAdminId();
        var lower = name.ToLower();

        var existing = await db.Set<TOption>()
            .AsNoTracking()
            .FirstOrDefaultAsync(o =>
                o.Name.ToLower() == lower &&
                (o.AdminId == null || (adminId.HasValue && o.AdminId == adminId.Value)));

        if (existing != null) return existing.Name;

        db.Set<TOption>().Add(new TOption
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
