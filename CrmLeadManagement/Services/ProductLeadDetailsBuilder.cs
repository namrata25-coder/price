using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using CrmLeadManagement.Models;

namespace CrmLeadManagement.Services;

public static partial class ProductLeadDetailsBuilder
{
    public static (int PlanIndex, int PricingIndex)? GetDefaultPricingSelection(Product product)
    {
        var plans = ProductLookupHelper.GetProductPlans(product);
        for (var planIndex = 0; planIndex < plans.Count; planIndex++)
        {
            var pricingIndex = plans[planIndex].Pricings.FindIndex(pricing => pricing.Price.HasValue);
            if (pricingIndex >= 0)
                return (planIndex, pricingIndex);
        }

        return null;
    }

    public static bool TryGetPricingSelection(
        Product product,
        int? planIndex,
        int? pricingIndex,
        out ProductPlanDetailItem? selectedPlan,
        out ProductPlanPricingItem? selectedPricing)
    {
        selectedPlan = null;
        selectedPricing = null;

        var plans = ProductLookupHelper.GetProductPlans(product);
        if (!planIndex.HasValue ||
            !pricingIndex.HasValue ||
            planIndex.Value < 0 ||
            planIndex.Value >= plans.Count)
        {
            return false;
        }

        var plan = plans[planIndex.Value];
        if (pricingIndex.Value < 0 || pricingIndex.Value >= plan.Pricings.Count)
            return false;

        var pricing = plan.Pricings[pricingIndex.Value];
        if (!pricing.Price.HasValue || pricing.Price.Value < 0)
            return false;

        selectedPlan = plan;
        selectedPricing = pricing;
        return true;
    }

    public static string CreateSnapshot(
        Product product,
        int? planIndex = null,
        int? pricingIndex = null,
        string? category = null,
        string? serviceType = null)
    {
        var snapshot = typeof(Product)
            .GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Where(property => property.Name is not nameof(Product.Plans)
                and not nameof(Product.AdminId)
                and not nameof(Product.ShareToken))
            .ToDictionary(property => property.Name, property => property.GetValue(product));

        snapshot[nameof(Product.Plans)] = product.Plans
            .OrderBy(plan => plan.SortOrder)
            .Select(plan => new
            {
                plan.Id,
                plan.PlanName,
                plan.Description,
                plan.SortOrder,
                Pricings = plan.Pricings
                    .OrderBy(pricing => pricing.SortOrder)
                    .Select(pricing => new
                    {
                        pricing.Id,
                        pricing.Duration,
                        pricing.Price,
                        pricing.SortOrder
                    })
            })
            .ToList();

        snapshot[nameof(Product.Category)] = category ?? product.Category;
        snapshot[nameof(Product.ServiceType)] = serviceType ?? product.ServiceType;

        var plans = ProductLookupHelper.GetProductPlans(product);
        var selectedPlan = planIndex.HasValue && planIndex.Value >= 0 && planIndex.Value < plans.Count
            ? plans[planIndex.Value]
            : null;
        var selectedPricing = selectedPlan != null &&
                              pricingIndex.HasValue &&
                              pricingIndex.Value >= 0 &&
                              pricingIndex.Value < selectedPlan.Pricings.Count
            ? selectedPlan.Pricings[pricingIndex.Value]
            : null;
        var selectedPrice = selectedPricing?.Price ?? product.Price;
        var taxAmount = ProductLookupHelper.ComputeTaxAmount(selectedPrice, product.TaxRate);

        snapshot["SelectedPlanIndex"] = planIndex;
        snapshot["SelectedPricingIndex"] = pricingIndex;
        snapshot["SelectedPlanName"] = selectedPlan?.PlanName;
        snapshot["SelectedPlanDescription"] = selectedPlan?.Description;
        snapshot["SelectedPlanDuration"] = selectedPricing?.Duration;
        snapshot["SelectedPlanPrice"] = selectedPrice;
        snapshot["SelectedPlanTaxRate"] = product.TaxRate;
        snapshot["SelectedPlanTaxAmount"] = taxAmount;
        snapshot["SelectedPlanTotalPrice"] = selectedPrice + taxAmount;

        return JsonSerializer.Serialize(snapshot);
    }

    public static bool IsOptionAllowed(
        string? selectedValue,
        string? originalValue,
        IReadOnlyCollection<string> options,
        bool allowEmpty = false)
    {
        if (string.IsNullOrWhiteSpace(selectedValue))
            return allowEmpty;

        return string.Equals(selectedValue, originalValue, StringComparison.OrdinalIgnoreCase) ||
               options.Contains(selectedValue, StringComparer.OrdinalIgnoreCase);
    }

    public static IReadOnlyList<ProductLeadDetailField> BuildFormFields(
        Product product,
        IReadOnlyList<string> categories,
        IReadOnlyList<string> serviceTypes,
        IReadOnlyList<TaxMaster> taxes)
    {
        return typeof(ProductInputModel)
            .GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Where(property => property.GetIndexParameters().Length == 0)
            .Select(property => BuildFormField(property, product, categories, serviceTypes, taxes))
            .ToList();
    }

    public static IReadOnlyList<ProductLeadDetailField> ReadSnapshotFields(string? snapshotJson)
    {
        if (string.IsNullOrWhiteSpace(snapshotJson))
            return Array.Empty<ProductLeadDetailField>();

        using var document = JsonDocument.Parse(snapshotJson);
        return document.RootElement
            .EnumerateObject()
            .Where(property => property.Name is not nameof(Product.ImagePath)
                and not nameof(Product.PdfPath)
                and not nameof(Product.Url)
                and not nameof(Product.Plans)
                and not nameof(Product.PlanType)
                and not nameof(Product.PlanDetailsJson)
                and not nameof(Product.LicenseValidity)
                and not "SelectedPlanIndex"
                and not "SelectedPricingIndex")
            .Select(property =>
            {
                var value = property.Value;
                var text = value.ValueKind switch
                {
                    JsonValueKind.Null => "",
                    JsonValueKind.True => "Yes",
                    JsonValueKind.False => "No",
                    JsonValueKind.Object or JsonValueKind.Array => JsonSerializer.Serialize(
                        value,
                        new JsonSerializerOptions { WriteIndented = true }),
                    _ => value.ToString()
                };
                var fileUrl = property.Name is nameof(Product.ImagePath) or nameof(Product.PdfPath)
                    ? text
                    : null;
                return new ProductLeadDetailField(
                    property.Name,
                    FormatLabel(property.Name),
                    text,
                    Array.Empty<ProductLeadOption>(),
                    fileUrl);
            })
            .ToList();
    }

    public static string GetSnapshotValue(string? snapshotJson, string propertyName)
    {
        if (string.IsNullOrWhiteSpace(snapshotJson))
            return "";

        using var document = JsonDocument.Parse(snapshotJson);
        return document.RootElement.TryGetProperty(propertyName, out var value)
            ? value.ToString()
            : "";
    }

    public static string GetLeadTotalPrice(string? snapshotJson)
    {
        var selectedTotal = GetSnapshotValue(snapshotJson, "SelectedPlanTotalPrice");
        if (decimal.TryParse(selectedTotal, NumberStyles.Number, CultureInfo.InvariantCulture, out var total))
            return total.ToString("0.00", CultureInfo.InvariantCulture);

        var productPrice = GetSnapshotValue(snapshotJson, nameof(Product.Price));
        if (decimal.TryParse(productPrice, NumberStyles.Number, CultureInfo.InvariantCulture, out var price) &&
            decimal.TryParse(
                GetSnapshotValue(snapshotJson, nameof(Product.TaxRate)),
                NumberStyles.Number,
                CultureInfo.InvariantCulture,
                out var taxRate))
        {
            return ProductLookupHelper.ComputeTotalPrice(price, taxRate)
                .ToString("0.00", CultureInfo.InvariantCulture);
        }

        return productPrice;
    }

    private static ProductLeadDetailField BuildFormField(
        PropertyInfo inputProperty,
        Product product,
        IReadOnlyList<string> categories,
        IReadOnlyList<string> serviceTypes,
        IReadOnlyList<TaxMaster> taxes)
    {
        if (inputProperty.Name == nameof(ProductInputModel.PlanItems))
        {
            var plans = product.Plans
                .OrderBy(plan => plan.SortOrder)
                .Select(plan =>
                {
                    var lines = new List<string> { plan.PlanName, plan.Description };
                    lines.AddRange(plan.Pricings
                        .OrderBy(pricing => pricing.SortOrder)
                        .Select(pricing => $"{pricing.Duration}: {pricing.Price.ToString("0.##", CultureInfo.InvariantCulture)}"));
                    return string.Join(Environment.NewLine, lines.Where(line => !string.IsNullOrWhiteSpace(line)));
                });
            return new ProductLeadDetailField(
                inputProperty.Name,
                FormatLabel(inputProperty.Name),
                string.Join(Environment.NewLine + Environment.NewLine, plans),
                Array.Empty<ProductLeadOption>());
        }

        if (inputProperty.Name == nameof(ProductInputModel.Image) ||
            inputProperty.Name == nameof(ProductInputModel.PdfFile))
        {
            var path = inputProperty.Name == nameof(ProductInputModel.Image)
                ? product.ImagePath
                : product.PdfPath;
            return new ProductLeadDetailField(
                inputProperty.Name,
                FormatLabel(inputProperty.Name),
                string.IsNullOrWhiteSpace(path) ? "No file attached" : Path.GetFileName(path),
                Array.Empty<ProductLeadOption>(),
                path);
        }

        var productProperty = typeof(Product).GetProperty(inputProperty.Name, BindingFlags.Instance | BindingFlags.Public);
        var value = productProperty?.GetValue(product);
        var textValue = FormatValue(value);
        var options = inputProperty.Name switch
        {
            nameof(ProductInputModel.Category) => AddCurrentOption(
                categories.Select(category => new ProductLeadOption(category, category)),
                product.Category),
            nameof(ProductInputModel.ServiceType) => AddCurrentOption(
                serviceTypes.Select(serviceType => new ProductLeadOption(serviceType, serviceType)),
                product.ServiceType),
            nameof(ProductInputModel.TaxId) => BuildTaxOptions(taxes, product),
            _ => Array.Empty<ProductLeadOption>()
        };

        if (inputProperty.Name == nameof(ProductInputModel.TaxId) && product.TaxId.HasValue)
        {
            var tax = taxes.FirstOrDefault(item => item.Id == product.TaxId.Value);
            textValue = tax is null
                ? product.TaxName ?? product.TaxId.Value.ToString(CultureInfo.InvariantCulture)
                : $"{tax.TaxName} ({tax.TaxType} {tax.TaxRate:0.##}%)";
        }

        return new ProductLeadDetailField(
            inputProperty.Name,
            FormatLabel(inputProperty.Name),
            textValue,
            options,
            SelectedOptionValue: inputProperty.Name == nameof(ProductInputModel.TaxId)
                ? product.TaxId?.ToString(CultureInfo.InvariantCulture)
                : textValue);
    }

    private static IReadOnlyList<ProductLeadOption> BuildTaxOptions(
        IReadOnlyList<TaxMaster> taxes,
        Product product)
    {
        var options = taxes
            .Select(tax => new ProductLeadOption(
                tax.Id.ToString(CultureInfo.InvariantCulture),
                $"{tax.TaxName} ({tax.TaxType} {tax.TaxRate:0.##}%)"))
            .ToList();

        if (product.TaxId.HasValue &&
            options.All(option => option.Value != product.TaxId.Value.ToString(CultureInfo.InvariantCulture)))
        {
            options.Add(new ProductLeadOption(
                product.TaxId.Value.ToString(CultureInfo.InvariantCulture),
                product.TaxName ?? product.TaxId.Value.ToString(CultureInfo.InvariantCulture)));
        }

        if (!product.TaxId.HasValue)
            options.Insert(0, new ProductLeadOption("", "No tax selected"));

        return options;
    }

    private static IReadOnlyList<ProductLeadOption> AddCurrentOption(
        IEnumerable<ProductLeadOption> options,
        string? currentValue)
    {
        var result = options.ToList();
        if (string.IsNullOrWhiteSpace(currentValue))
        {
            result.Insert(0, new ProductLeadOption("", "--"));
        }
        else if (result.All(option => !string.Equals(option.Value, currentValue, StringComparison.OrdinalIgnoreCase)))
        {
            result.Add(new ProductLeadOption(currentValue, currentValue));
        }
        return result;
    }

    private static string FormatValue(object? value) => value switch
    {
        null => "",
        bool boolean => boolean ? "Yes" : "No",
        DateTime date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        decimal number => number.ToString("0.##", CultureInfo.InvariantCulture),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? ""
    };

    private static string FormatLabel(string name)
    {
        var displayName = typeof(ProductInputModel)
            .GetProperty(name, BindingFlags.Instance | BindingFlags.Public)?
            .GetCustomAttribute<DisplayAttribute>()?
            .GetName();
        return displayName ?? PascalCaseWords().Replace(name, "$1 $2");
    }

    [GeneratedRegex("([a-z0-9])([A-Z])")]
    private static partial Regex PascalCaseWords();
}
