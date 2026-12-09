namespace CrmLeadManagement.Models;

/// <summary>
/// Dynamic business sub-category option scoped to a Company Category (e.g., Restaurant -> Veg, Non-Veg, Both).
/// </summary>
public class CompanySubCategoryOption
{
    public int Id { get; set; }
    public int? AdminId { get; set; }
    public string CategoryName { get; set; } = "";
    public string Name { get; set; } = "";
    public int SortOrder { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public static class CompanySubCategoryDefaults
{
    public static readonly IReadOnlyDictionary<string, string[]> ByCategory =
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["Restaurant"] = new[] { "Veg", "Non-Veg", "Both" },
            ["Hospital"] = new[] { "Multi-Specialty", "Clinic", "Diagnostic Center", "Dental", "Pharmacy" },
            ["Tourism"] = new[] { "Tour Operator", "Travel Agency", "Hotel / Resort", "Ticketing" },
            ["Salon"] = new[] { "Unisex Salon", "Men's Salon", "Women's Salon", "Spa & Wellness" },
            ["Education"] = new[] { "School", "College", "Coaching Institute", "EdTech / Online" },
            ["Real Estate"] = new[] { "Residential", "Commercial", "Builder / Developer", "Brokerage" },
            ["Automobile"] = new[] { "Showroom", "Service Center", "Spare Parts", "Used Cars" },
            ["Gym & Fitness"] = new[] { "Gym", "Yoga / Pilates", "CrossFit", "Wellness Studio" },
            ["Retail"] = new[] { "Grocery / Supermarket", "Apparel / Fashion", "Electronics", "General Store" },
            ["Other"] = new[] { "B2B", "B2C", "Enterprise", "Startup" }
        };
}
