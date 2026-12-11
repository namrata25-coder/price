using System.Text.Json.Serialization;

namespace CrmLeadManagement.Models;

/// <summary>
/// Photo of a customer's business attached to a Lead.
/// </summary>
public class LeadImage
{
    public int Id { get; set; }

    [JsonIgnore]
    public int LeadId { get; set; }

    [JsonIgnore]
    public int? AdminId { get; set; }

    public string ImagePath { get; set; } = "";
    public string FileName { get; set; } = "";
    public string? Caption { get; set; }
    public string UploadedBy { get; set; } = "";
    public string UploadedAt { get; set; } = "";
}
