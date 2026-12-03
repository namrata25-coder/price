namespace CrmLeadManagement.Models;

/// <summary>Shared contract for tenant-scoped dynamic product dropdown lookup tables.</summary>
public interface ITenantLookupOption
{
    int? AdminId { get; set; }
    string Name { get; set; }
    DateTime CreatedAt { get; set; }
}

/// <summary>
/// Dynamic category option for Portfolio Products.
/// Scoped per tenant (AdminId = null means global default visible to all companies).
/// </summary>
public class ProductCategoryOption : ITenantLookupOption
{
    public int Id { get; set; }
    public int? AdminId { get; set; }
    public string Name { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Dynamic plan option (e.g., Basic, Standard, Premium) for Portfolio Products.
/// </summary>
public class ProductPlanOption : ITenantLookupOption
{
    public int Id { get; set; }
    public int? AdminId { get; set; }
    public string Name { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Dynamic license validity option (e.g., Monthly, Yearly, Lifetime) for Portfolio Products.
/// </summary>
public class ProductLicenseValidityOption : ITenantLookupOption
{
    public int Id { get; set; }
    public int? AdminId { get; set; }
    public string Name { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Dynamic product service type option (e.g., App, Web, Custom Software) for Portfolio Products.
/// </summary>
public class ProductServiceTypeOption : ITenantLookupOption
{
    public int Id { get; set; }
    public int? AdminId { get; set; }
    public string Name { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
