namespace CrmLeadManagement.Models;

/// <summary>Lead details and the product to associate when creating a product lead.</summary>
public sealed class ProductLeadInputModel : LeadInputModel
{
    public int ProductId { get; set; }
    public int? ProductPlanIndex { get; set; }
    public int? ProductPricingIndex { get; set; }
    public string? ProductCategory { get; set; }
    public string? ProductServiceType { get; set; }
}

public sealed class ProductLeadFormViewModel
{
    public ProductLeadInputModel Input { get; init; } = new();
    public Product Product { get; init; } = new();
    public IReadOnlyList<ProductPlanDetailItem> ProductPlans { get; init; } = Array.Empty<ProductPlanDetailItem>();
    public IReadOnlyList<ProductLeadDetailField> ProductFields { get; init; } = Array.Empty<ProductLeadDetailField>();
}

public sealed record ProductLeadOption(string Value, string Label);

public sealed record ProductLeadDetailField(
    string Name,
    string Label,
    string Value,
    IReadOnlyList<ProductLeadOption> Options,
    string? FileUrl = null,
    string? SelectedOptionValue = null);

public sealed record ProductLeadListItem(
    Lead Lead,
    string ProductName,
    string ProductCategory,
    string ProductServiceType,
    string ProductPrice);
