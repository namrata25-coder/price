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
