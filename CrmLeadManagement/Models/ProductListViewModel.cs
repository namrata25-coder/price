namespace CrmLeadManagement.Models;

public class ProductListViewModel
{
    public IReadOnlyList<Product> Products { get; set; } = Array.Empty<Product>();
    public string Search { get; set; } = "";
    public int Page { get; set; }
    public int PageSize { get; set; }
    public int TotalCount { get; set; }
    public int TotalPages { get; set; }
    public ProductInputModel Input { get; set; } = new();
    public IReadOnlyList<string> Categories { get; set; } = Array.Empty<string>();
    public IReadOnlyList<string> Plans { get; set; } = Array.Empty<string>();
    public IReadOnlyList<string> ServiceTypes { get; set; } = Array.Empty<string>();
    public IReadOnlyList<TaxMaster> Taxes { get; set; } = Array.Empty<TaxMaster>();
}
