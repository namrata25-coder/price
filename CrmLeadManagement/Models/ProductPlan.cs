namespace CrmLeadManagement.Models;

public class ProductPlan
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public string PlanName { get; set; } = "";
    public string Description { get; set; } = "";
    public int SortOrder { get; set; }

    public Product? Product { get; set; }
    public List<ProductPlanPricing> Pricings { get; set; } = new();
}

public class ProductPlanPricing
{
    public int Id { get; set; }
    public int ProductPlanId { get; set; }
    public string Duration { get; set; } = "";
    public decimal Price { get; set; }
    public int SortOrder { get; set; }

    public ProductPlan? ProductPlan { get; set; }
}
