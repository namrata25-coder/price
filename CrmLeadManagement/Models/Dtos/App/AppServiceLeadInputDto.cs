using System.ComponentModel.DataAnnotations;

namespace CrmLeadManagement.Models.Dtos.App;

/// <summary>Request body for POST /api/v1/app/services/leads.</summary>
public sealed class AppServiceLeadInputDto
{
    [Range(1, int.MaxValue)]
    public int ServiceId { get; set; }

    [Required, StringLength(200)]
    public string LeadName { get; set; } = "";

    [Required, StringLength(200)]
    public string CompanyName { get; set; } = "";

    [Required, StringLength(50)]
    public string MobileNumber { get; set; } = "";

    [Required, EmailAddress, StringLength(200)]
    public string Email { get; set; } = "";

    [StringLength(200)]
    public string? Designation { get; set; }

    [StringLength(500)]
    public string? Address { get; set; }

    [StringLength(200)]
    public string? City { get; set; }

    [StringLength(200)]
    public string? State { get; set; }

    [StringLength(200)]
    public string? Country { get; set; }

    [StringLength(200)]
    public string? Source { get; set; }

    [StringLength(100)]
    public string? LeadStatus { get; set; }

    [StringLength(200)]
    public string? AssignedTo { get; set; }

    [StringLength(20)]
    public string? Priority { get; set; } = "Medium";

    public string? FollowUpDate { get; set; }

    [StringLength(4000)]
    public string? Remarks { get; set; }

    public int? TaxId { get; set; }

    /// <summary>Web, App or Both.</summary>
    [StringLength(20)]
    public string? ServiceType { get; set; }

    [StringLength(100)]
    public string? PricingRange { get; set; }

    [StringLength(100)]
    public string? DeliveryTime { get; set; }
}
