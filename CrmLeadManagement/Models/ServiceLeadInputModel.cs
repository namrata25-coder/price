namespace CrmLeadManagement.Models;

public sealed class ServiceLeadInputModel : LeadInputModel
{
    public int ServiceId { get; set; }
    public int? TaxId { get; set; }
    public string? ServiceType { get; set; }
    public List<string> TechStack { get; set; } = new();
    public List<string> Platforms { get; set; } = new();
    public string? PricingRange { get; set; }
    public string? DeliveryTime { get; set; }
}

public sealed class ServiceLeadFormViewModel
{
    public ServiceLeadInputModel Input { get; init; } = new();
    public PortfolioService Service { get; init; } = new();
    public IReadOnlyList<ServiceLeadDetailField> ServiceFields { get; init; } = Array.Empty<ServiceLeadDetailField>();
    public IReadOnlyList<TaxMaster> Taxes { get; init; } = Array.Empty<TaxMaster>();
}

public sealed record ServiceLeadDetailField(
    string Name,
    string Label,
    string Value,
    IReadOnlyList<string> Options,
    IReadOnlyList<string> SelectedValues,
    bool IsMultiSelect = false,
    string? FileUrl = null);

public sealed record ServiceLeadListItem(
    Lead Lead,
    string ServiceName,
    string ServiceCategory,
    string ServiceType,
    string ServicePrice);
