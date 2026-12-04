namespace CrmLeadManagement.Models;

public class PortfolioServicePageViewModel
{
    public PortfolioServiceInputModel Input { get; set; } = new();
    public IReadOnlyList<PortfolioService> Services { get; set; } = Array.Empty<PortfolioService>();
    public int? EditingServiceId { get; set; }

    /// <summary>Dropdown options per category (TechStack, Platform, PricingRange, DeliveryTime).</summary>
    public Dictionary<string, List<ServiceOption>> Options { get; set; } = new();

    public List<ServiceOption> OptionsFor(string category) =>
        Options.TryGetValue(category, out var list) ? list : new List<ServiceOption>();
}
