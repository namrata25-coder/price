namespace CrmLeadManagement.Models;

/// <summary>Lead details and the product to associate when creating or updating a product lead.</summary>
public sealed class ProductLeadInputModel : LeadInputModel
{
    public int ProductId { get; set; }
}

public sealed class ProductLeadFormViewModel
{
    public ProductLeadInputModel Input { get; init; } = new();
    public Product Product { get; init; } = new();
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
