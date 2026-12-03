namespace CrmLeadManagement.Models;

public class Product
{
    public int Id { get; set; }
    public int? AdminId { get; set; }
    public string Name { get; set; } = "";
    public DateTime? Date { get; set; }
    public string? Category { get; set; }
    public string? PlanType { get; set; }
    public string? PlanDetailsJson { get; set; }
    public string? LicenseValidity { get; set; }
    public string? ServiceType { get; set; }
    public string? ProductCode { get; set; }
    public string Description { get; set; } = "";
    public string Features { get; set; } = "";
    public decimal Price { get; set; }
    public int? TaxId { get; set; }
    public string? TaxName { get; set; }
    public string? TaxType { get; set; }
    public decimal TaxRate { get; set; }
    public string? Url { get; set; }
    public string? ImagePath { get; set; }   // naya: "/uploads/products/abc123.jpg"
    public string? PdfPath { get; set; }     // "/uploads/products/pdfs/abc123.pdf"
    public string? ShareToken { get; set; }
    public List<ProductPlan> Plans { get; set; } = new();
}