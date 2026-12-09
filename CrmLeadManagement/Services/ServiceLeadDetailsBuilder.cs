using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using CrmLeadManagement.Models;

namespace CrmLeadManagement.Services;

public static partial class ServiceLeadDetailsBuilder
{
    private static readonly string[] ServiceTypes = { "Web", "App", "Both" };

    public static IReadOnlyList<ServiceLeadDetailField> BuildFormFields(
        PortfolioService service,
        IReadOnlyDictionary<string, List<ServiceOption>> options,
        ServiceLeadInputModel input)
    {
        var fields = new List<ServiceLeadDetailField>
        {
            new(
                nameof(PortfolioService.Category),
                "Industry",
                service.Category ?? "",
                Array.Empty<string>(),
                Array.Empty<string>())
        };

        foreach (var inputProperty in typeof(PortfolioServiceInputModel)
                     .GetProperties(BindingFlags.Instance | BindingFlags.Public)
                     .Where(property => property.GetIndexParameters().Length == 0))
        {
            var serviceProperty = typeof(PortfolioService).GetProperty(inputProperty.Name);
            if (serviceProperty is null)
                continue;

            var value = serviceProperty.GetValue(service);
            var rawValue = FormatValue(value);
            var isMultiSelect = inputProperty.Name is nameof(PortfolioServiceInputModel.TechStack)
                or nameof(PortfolioServiceInputModel.Platforms);
            var (category, availableOptions) = GetOptions(inputProperty.Name, options);
            var optionValues = availableOptions.ToList();

            var selectedValues = inputProperty.Name switch
            {
                nameof(PortfolioServiceInputModel.Type) =>
                    SingleValue(input.ServiceType, service.Type),
                nameof(PortfolioServiceInputModel.TechStack) =>
                    input.TechStack is { Count: > 0 } ? input.TechStack : ServiceOptionCategories.Split(service.TechStack),
                nameof(PortfolioServiceInputModel.Platforms) =>
                    input.Platforms is { Count: > 0 } ? input.Platforms : ServiceOptionCategories.Split(service.Platforms),
                nameof(PortfolioServiceInputModel.PricingRange) =>
                    SingleValue(input.PricingRange, service.PricingRange),
                nameof(PortfolioServiceInputModel.DeliveryTime) =>
                    SingleValue(input.DeliveryTime, service.DeliveryTime),
                _ => Array.Empty<string>()
            };

            AddSavedValues(optionValues, selectedValues);
            if (optionValues.Count == 1 && selectedValues.Count == 0)
                selectedValues = new[] { optionValues[0] };

            var displayValue = selectedValues.Count > 0 && optionValues.Count > 0
                ? string.Join(", ", selectedValues)
                : rawValue;
            var fileUrl = inputProperty.Name == nameof(PortfolioServiceInputModel.DemoLink)
                ? service.DemoLink
                : null;

            fields.Add(new ServiceLeadDetailField(
                inputProperty.Name,
                category is null ? FormatLabel(inputProperty.Name) : ServiceOptionCategories.Label(category),
                displayValue,
                optionValues,
                selectedValues,
                isMultiSelect,
                fileUrl));
        }

        return fields;
    }

    public static IReadOnlyList<ServiceLeadDetailField> ReadSnapshotFields(string? snapshotJson)
    {
        if (string.IsNullOrWhiteSpace(snapshotJson))
            return Array.Empty<ServiceLeadDetailField>();

        try
        {
            using var document = JsonDocument.Parse(snapshotJson);
            return document.RootElement
                .EnumerateObject()
                .Where(property => property.Name is not "AdminId" and not "Id" and not "SelectedTaxId")
                .Select(property =>
                {
                    var value = property.Value;
                    var text = value.ValueKind switch
                    {
                        JsonValueKind.Null => "",
                        JsonValueKind.True => "Yes",
                        JsonValueKind.False => "No",
                        JsonValueKind.Array => string.Join(", ", value.EnumerateArray().Select(item => item.ToString())),
                        JsonValueKind.Object => JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }),
                        _ => value.ToString()
                    };
                    var fileUrl = property.Name is nameof(PortfolioService.ImagePath)
                        ? text
                        : property.Name is nameof(PortfolioService.DemoLink) && Uri.TryCreate(text, UriKind.Absolute, out var uri) &&
                          (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
                            ? text
                            : null;

                    return new ServiceLeadDetailField(
                        property.Name,
                        FormatLabel(property.Name),
                        text,
                        Array.Empty<string>(),
                        Array.Empty<string>(),
                        FileUrl: fileUrl);
                })
                .ToList();
        }
        catch (JsonException)
        {
            return Array.Empty<ServiceLeadDetailField>();
        }
    }

    public static string CreateSnapshot(PortfolioService service, ServiceLeadInputModel input, TaxMaster? tax)
    {
        var snapshot = typeof(PortfolioService)
            .GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Where(property => property.Name != nameof(PortfolioService.AdminId))
            .ToDictionary(property => property.Name, property => property.GetValue(service));

        snapshot[nameof(PortfolioService.Type)] = input.ServiceType?.Trim();
        snapshot[nameof(PortfolioService.TechStack)] = string.Join(", ", input.TechStack ?? new List<string>());
        snapshot[nameof(PortfolioService.Platforms)] = string.Join(", ", input.Platforms ?? new List<string>());
        snapshot[nameof(PortfolioService.PricingRange)] = input.PricingRange?.Trim();
        snapshot[nameof(PortfolioService.DeliveryTime)] = input.DeliveryTime?.Trim();

        var rate = tax?.TaxRate ?? 0m;
        var taxAmount = ProductLookupHelper.ComputeTaxAmount(service.Price, rate);
        snapshot["SelectedTaxId"] = tax?.Id;
        snapshot["TaxName"] = tax?.TaxName ?? "No Tax";
        snapshot["TaxType"] = tax?.TaxType ?? "";
        snapshot["TaxRate"] = rate;
        snapshot["TaxAmount"] = taxAmount;
        snapshot["TotalPrice"] = service.Price + taxAmount;

        return JsonSerializer.Serialize(snapshot);
    }

    public static string GetSnapshotValue(string? snapshotJson, string propertyName)
    {
        if (string.IsNullOrWhiteSpace(snapshotJson))
            return "";

        try
        {
            using var document = JsonDocument.Parse(snapshotJson);
            if (!document.RootElement.TryGetProperty(propertyName, out var value))
                return "";
            return value.ValueKind == JsonValueKind.Null ? "" : value.ToString();
        }
        catch (JsonException)
        {
            return "";
        }
    }

    public static string GetLeadTotalPrice(string? snapshotJson)
    {
        var total = GetSnapshotValue(snapshotJson, "TotalPrice");
        if (decimal.TryParse(total, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsedTotal))
            return parsedTotal.ToString("0.00", CultureInfo.InvariantCulture);

        return GetSnapshotValue(snapshotJson, nameof(PortfolioService.Price));
    }

    public static IReadOnlyList<(string Field, string Message)> ValidateSelections(
        ServiceLeadInputModel input,
        PortfolioService service,
        IReadOnlyDictionary<string, List<ServiceOption>> options)
    {
        var errors = new List<(string Field, string Message)>();
        if (!IsAllowed(input.ServiceType, ServiceTypes, service.Type))
            errors.Add((nameof(input.ServiceType), "Select a valid service type."));

        ValidateMultiple(input.TechStack ?? new List<string>(), ServiceOptionCategories.TechStack, service.TechStack, options, nameof(input.TechStack), errors);
        ValidateMultiple(input.Platforms ?? new List<string>(), ServiceOptionCategories.Platform, service.Platforms, options, nameof(input.Platforms), errors);
        if (input.Platforms is null || input.Platforms.Count == 0)
            errors.Add((nameof(input.Platforms), "Select at least one platform."));

        ValidateSingle(input.PricingRange, ServiceOptionCategories.PricingRange, service.PricingRange, options, nameof(input.PricingRange), errors);
        ValidateSingle(input.DeliveryTime, ServiceOptionCategories.DeliveryTime, service.DeliveryTime, options, nameof(input.DeliveryTime), errors);
        return errors;
    }

    private static void ValidateMultiple(
        IEnumerable<string>? selected,
        string category,
        string? existing,
        IReadOnlyDictionary<string, List<ServiceOption>> options,
        string field,
        ICollection<(string Field, string Message)> errors)
    {
        var allowed = GetAllowedValues(category, existing, options);
        if ((selected ?? Array.Empty<string>())
            .Any(value => !string.IsNullOrWhiteSpace(value) && !allowed.Contains(value.Trim(), StringComparer.OrdinalIgnoreCase)))
        {
            errors.Add((field, $"Select valid {ServiceOptionCategories.Label(category)} options."));
        }
    }

    private static void ValidateSingle(
        string? selected,
        string category,
        string? existing,
        IReadOnlyDictionary<string, List<ServiceOption>> options,
        string field,
        ICollection<(string Field, string Message)> errors)
    {
        var allowed = GetAllowedValues(category, existing, options);
        if (string.IsNullOrWhiteSpace(selected) ||
            !allowed.Contains(selected.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            errors.Add((field, $"Select a valid {ServiceOptionCategories.Label(category)}."));
        }
    }

    private static List<string> GetAllowedValues(
        string category,
        string? existing,
        IReadOnlyDictionary<string, List<ServiceOption>> options)
    {
        var values = options.TryGetValue(category, out var optionsForCategory)
            ? optionsForCategory.Select(option => option.Value).ToList()
            : new List<string>();
        AddSavedValues(values, ServiceOptionCategories.Split(existing));
        return values;
    }

    private static bool IsAllowed(string? selected, IReadOnlyCollection<string> options, string? original) =>
        !string.IsNullOrWhiteSpace(selected) &&
        (options.Contains(selected.Trim(), StringComparer.OrdinalIgnoreCase) ||
         string.Equals(selected.Trim(), original?.Trim(), StringComparison.OrdinalIgnoreCase));

    private static (string? Category, IReadOnlyList<string> Options) GetOptions(
        string propertyName,
        IReadOnlyDictionary<string, List<ServiceOption>> options)
    {
        var category = propertyName switch
        {
            nameof(PortfolioServiceInputModel.Type) => null,
            nameof(PortfolioServiceInputModel.TechStack) => ServiceOptionCategories.TechStack,
            nameof(PortfolioServiceInputModel.Platforms) => ServiceOptionCategories.Platform,
            nameof(PortfolioServiceInputModel.PricingRange) => ServiceOptionCategories.PricingRange,
            nameof(PortfolioServiceInputModel.DeliveryTime) => ServiceOptionCategories.DeliveryTime,
            _ => null
        };

        if (propertyName == nameof(PortfolioServiceInputModel.Type))
            return (null, ServiceTypes);
        if (category is null || !options.TryGetValue(category, out var matches))
            return (category, Array.Empty<string>());

        return (category, matches.Select(option => option.Value).ToList());
    }

    private static IReadOnlyList<string> SingleValue(string? selected, string? fallback) =>
        new[] { string.IsNullOrWhiteSpace(selected) ? fallback ?? "" : selected.Trim() }
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .ToList();

    private static void AddSavedValues(List<string> values, IEnumerable<string> savedValues)
    {
        foreach (var value in savedValues.Select(item => item?.Trim() ?? "").Where(item => item.Length > 0))
        {
            if (!values.Contains(value, StringComparer.OrdinalIgnoreCase))
                values.Add(value);
        }
    }

    private static string FormatValue(object? value) => value switch
    {
        null => "",
        decimal decimalValue => decimalValue.ToString("0.00", CultureInfo.InvariantCulture),
        _ => value.ToString() ?? ""
    };

    private static string FormatLabel(string name) =>
        Regex.Replace(name, "([a-z0-9])([A-Z])", "$1 $2");
}
