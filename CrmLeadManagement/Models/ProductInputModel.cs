using System.ComponentModel.DataAnnotations;

namespace CrmLeadManagement.Models;

public class ProductInputModel : IValidatableObject
{
    [Required(ErrorMessage = "Product name is required.")]
    [StringLength(200, ErrorMessage = "Product name can be at most 200 characters.")]
    public string Name { get; set; } = "";

    [DataType(DataType.Date)]
    public DateTime? Date { get; set; } = DateTime.Today;

    [Required(ErrorMessage = "Please select a category.")]
    [StringLength(200, ErrorMessage = "Category can be at most 200 characters.")]
    public string? Category { get; set; }

    [StringLength(500, ErrorMessage = "Plan can be at most 500 characters.")]
    public string? PlanType { get; set; }

    public List<ProductPlanDetailItem> PlanItems { get; set; } = new();

    public string? PlanDetailsJson { get; set; }

    [StringLength(100, ErrorMessage = "Product service type can be at most 100 characters.")]
    public string? ServiceType { get; set; }

    [StringLength(100, ErrorMessage = "Product Code / SKU ID can be at most 100 characters.")]
    public string? ProductCode { get; set; }

    [Required(ErrorMessage = "Description is required.")]
    [StringLength(4000, ErrorMessage = "Description can be at most 4000 characters.")]
    public string Description { get; set; } = "";

    [Required(ErrorMessage = "At least one feature is required.")]
    [StringLength(4000, ErrorMessage = "Features can be at most 4000 characters in total.")]
    public string Features { get; set; } = "";

    [Required(ErrorMessage = "Price is required.")]
    [Range(typeof(decimal), "0", "9999999999999999.99", ErrorMessage = "Price must be 0 or more.")]
    public decimal Price { get; set; }

    public int? TaxId { get; set; }

    [StringLength(20)]
    public string? TaxType { get; set; }

    public decimal? TaxRate { get; set; }

    private string? _url;

    public IFormFile? Image { get; set; }

    public IFormFile? PdfFile { get; set; }

    // The form shows a fixed "https://" prefix, so users naturally type "www.example.com".
    // Add the scheme here so that input is accepted instead of failing validation.
    [StringLength(2048, ErrorMessage = "URL can be at most 2048 characters.")]
    public string? Url
    {
        get => _url;
        set
        {
            var trimmed = value?.Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                _url = null;
            }
            else if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                     trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                     trimmed.Contains("://"))
            {
                _url = trimmed;
            }
            else
            {
                _url = "https://" + trimmed;
            }
        }
    }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!string.IsNullOrWhiteSpace(Url) &&
            (!Uri.TryCreate(Url, UriKind.Absolute, out var uri) ||
             (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
             !uri.Host.Contains('.')))
        {
            yield return new ValidationResult("Enter a valid website address, e.g. www.example.com/product", new[] { nameof(Url) });
        }

        foreach (var err in CrmLeadManagement.Services.ProductLookupHelper.ValidatePlanItems(PlanItems, PlanDetailsJson))
        {
            yield return new ValidationResult(err.ErrorMessage, new[] { err.MemberName });
        }
    }
}

public class ProductPlanPricingItem
{
    public int? Id { get; set; }
    public string Duration { get; set; } = "";
    public decimal? Price { get; set; }
}

public class ProductPlanDetailLine
{
    public bool IsSelected { get; set; } = true;
    public string Text { get; set; } = "";
}

public class ProductPlanDetailItem
{
    public int? Id { get; set; }
    public string PlanName { get; set; } = "";
    public string? Description { get; set; }
    public List<ProductPlanPricingItem> Pricings { get; set; } = new();

    // Legacy compatibility fields for reading older PlanDetailsJson payloads
    public string? Detail { get; set; }
    public bool IsSelected { get; set; } = true;
    public List<ProductPlanDetailLine> DetailLines { get; set; } = new();
}