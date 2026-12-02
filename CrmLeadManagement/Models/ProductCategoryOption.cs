namespace CrmLeadManagement.Models;

/// <summary>
/// Dynamic category option for Portfolio Products.
/// Scoped per tenant (AdminId = null means global default visible to all companies).
/// </summary>
public class ProductCategoryOption
{
    public int Id { get; set; }
    public int? AdminId { get; set; }
    public string Name { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
