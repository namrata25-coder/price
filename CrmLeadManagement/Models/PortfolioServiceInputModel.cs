using System.ComponentModel.DataAnnotations;

namespace CrmLeadManagement.Models;

public class PortfolioServiceInputModel : IValidatableObject
{
    [Required(ErrorMessage = "Project name is required.")]
    [StringLength(200, ErrorMessage = "Project name can be at most 200 characters.")]
    public string ProjectName { get; set; } = "";

    /// <summary>
    /// Industry category name (Portfolio → Industry). The service is shown inside the industry with this name.
    /// Empty = "Other" (not linked to an industry).
    /// </summary>
    [StringLength(200, ErrorMessage = "Category can be at most 200 characters.")]
    public string? Category { get; set; }

    [Required(ErrorMessage = "Select a service type.")]
    [RegularExpression("^(?i)(Web|App|Both)$", ErrorMessage = "Select Web, App, or Both.")]
    public string Type { get; set; } = "";

    [Required(ErrorMessage = "Description is required.")]
    [StringLength(4000, ErrorMessage = "Description can be at most 4000 characters.")]
    public string Description { get; set; } = "";

    [Required(ErrorMessage = "At least one feature is required.")]
    [StringLength(4000, ErrorMessage = "Features can be at most 4000 characters in total.")]
    public string Features { get; set; } = "";

    [Required(ErrorMessage = "Price is required.")]
    [Range(typeof(decimal), "0", "9999999999999999.99", ErrorMessage = "Price must be 0 or more.")]
    public decimal Price { get; set; }

    [StringLength(2048, ErrorMessage = "Demo link can be at most 2048 characters.")]
    public string? DemoLink { get; set; }

    // Dynamic dropdown fields (options come from the ServiceOptions table)
    public List<string> TechStack { get; set; } = new();

    public List<string> Platforms { get; set; } = new();

    [Required(ErrorMessage = "Select a pricing range.")]
    [StringLength(100)]
    public string? PricingRange { get; set; }

    [Required(ErrorMessage = "Select a delivery time.")]
    [StringLength(100)]
    public string? DeliveryTime { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!string.IsNullOrWhiteSpace(DemoLink))
        {
            var link = DemoLink.Trim();
            if (!link.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !link.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                link = "https://" + link;
            }

            if (!Uri.TryCreate(link, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
                !uri.Host.Contains('.'))
            {
                yield return new ValidationResult("Enter a valid demo URL, e.g. www.example.com/demo", new[] { nameof(DemoLink) });
            }
        }
    }
}
