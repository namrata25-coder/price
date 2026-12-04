namespace CrmLeadManagement.Models;

/// <summary>
/// One dropdown option for the Add Service form (Technology Stack, Platform,
/// Pricing Range, Delivery Time). Options are stored in the database so admins
/// can add or remove them from the Service page without code changes.
/// AdminId = null means a global option (Super Admin / default); otherwise the
/// option belongs to one company.
/// </summary>
public class ServiceOption
{
    public int Id { get; set; }
    public int? AdminId { get; set; }
    public string Category { get; set; } = "";
    public string Value { get; set; } = "";
    public int SortOrder { get; set; }
}

public static class ServiceOptionCategories
{
    public const string TechStack = "TechStack";
    public const string Platform = "Platform";
    public const string PricingRange = "PricingRange";
    public const string DeliveryTime = "DeliveryTime";

    public static readonly string[] All = { TechStack, Platform, PricingRange, DeliveryTime };

    public static string Label(string category) => category switch
    {
        TechStack => "Technology Stack",
        Platform => "Platform",
        PricingRange => "Pricing Range",
        DeliveryTime => "Delivery Time",
        _ => category
    };

    /// <summary>Technology Stack and Platform allow several values (stored comma separated).</summary>
    public static bool IsMultiSelect(string category) => category is TechStack or Platform;

    public static bool IsValid(string? category) =>
        !string.IsNullOrWhiteSpace(category) && All.Contains(category);

    /// <summary>Default options created once (as global options) the first time the page opens.</summary>
    public static readonly Dictionary<string, string[]> Defaults = new()
    {
        [TechStack] = new[]
        {
            "React", "Angular", "Vue.js", "Next.js", "HTML / CSS / JavaScript",
            ".NET Core", "Node.js", "PHP / Laravel", "Python / Django", "Java / Spring Boot",
            "Flutter", "React Native", "Kotlin", "Swift",
            "SQL Server", "MySQL", "PostgreSQL", "MongoDB", "AWS", "Azure"
        },
        [Platform] = new[] { "Website", "Android", "iOS", "Windows", "Cloud", "On-Premise" },
        [PricingRange] = new[]
        {
            "Under ₹10,000", "₹10,000 – ₹25,000", "₹25,000 – ₹50,000", "₹50,000 – ₹1,00,000",
            "₹1,00,000 – ₹5,00,000", "Above ₹5,00,000", "Custom Quote"
        },
        [DeliveryTime] = new[]
        {
            "1 Week", "2 Weeks", "3 – 4 Weeks", "1 – 2 Months", "2 – 3 Months", "3 – 6 Months", "6+ Months"
        }
    };

    public static List<string> Split(string? csv) =>
        string.IsNullOrWhiteSpace(csv)
            ? new List<string>()
            : csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
}
