using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;

namespace CrmLeadManagement.Models;

// Input models for the Industry catalog APIs. The same classes are used for
// multipart/form-data and application/json requests.
//  - multipart: send the image file in "Image"
//  - JSON: send the image as base64 in "ImageBase64" (data URL or raw base64) with "ImageFileName"
//  - extra fields: "CustomFields" (JSON array of {Label, Value}) or "CustomFieldsJson" (same array as a string)

public class IndustryCategoryInput
{
    public string? Name { get; set; }
    public string? Icon { get; set; }
    public string? ShortDescription { get; set; }
    public string? FullDescription { get; set; }
    public bool? IsActive { get; set; }
    public int? SortOrder { get; set; }

    [JsonIgnore] public IFormFile? Image { get; set; }
    public string? ImageBase64 { get; set; }
    public string? ImageFileName { get; set; }
    public bool RemoveImage { get; set; }
}

/// <summary>Fields shared by products, services and custom software.</summary>
public abstract class IndustryItemInputBase
{
    public int? IndustryCategoryId { get; set; }
    public int? TaxId { get; set; }
    public string? Name { get; set; }
    public string? ShortDescription { get; set; }
    public string? FullDescription { get; set; }
    public string? Features { get; set; }
    public string? Technologies { get; set; }
    public string? PricingType { get; set; }
    public string? PricingDetails { get; set; }
    public string? Status { get; set; }

    public List<IndustryCustomField>? CustomFields { get; set; }
    public string? CustomFieldsJson { get; set; }

    [JsonIgnore] public IFormFile? Image { get; set; }
    public string? ImageBase64 { get; set; }
    public string? ImageFileName { get; set; }
    public bool RemoveImage { get; set; }
}

public class IndustryProductInput : IndustryItemInputBase
{
    public string? ProductType { get; set; }
    public string? Modules { get; set; }
    public string? Platforms { get; set; }
    public string? DemoUrl { get; set; }
    public string? LiveUrl { get; set; }
    public decimal? DevelopmentPrice { get; set; }
    public decimal? MonthlyMaintenancePrice { get; set; }
    public decimal? YearlyMaintenancePrice { get; set; }
}

public class IndustryServiceInput : IndustryItemInputBase
{
    public string? ServiceType { get; set; }
    public string? Deliverables { get; set; }          // scope of work, one per line
    public string? DeliveryTime { get; set; }
    public int? RevisionsIncluded { get; set; }
    public string? SupportPeriod { get; set; }
    public decimal? StartingPrice { get; set; }
    public decimal? HourlyRate { get; set; }
    public decimal? MonthlyPrice { get; set; }
    public string? PortfolioUrl { get; set; }
}

public class IndustryCustomSoftwareInput : IndustryItemInputBase
{
    public string? SoftwareCategory { get; set; }
    public string? ProjectType { get; set; }
    public string? Modules { get; set; }
    public string? DeploymentType { get; set; }
    public string? Platforms { get; set; }
    public string? UserLimit { get; set; }
    public string? Integrations { get; set; }
    public string? DevelopmentTimeline { get; set; }
    public decimal? DevelopmentPrice { get; set; }
    public decimal? MonthlyMaintenancePrice { get; set; }
    public decimal? YearlyMaintenancePrice { get; set; }
    public string? LicenseType { get; set; }
    public string? DemoUrl { get; set; }
    public string? LiveUrl { get; set; }
}
