namespace CrmLeadManagement.Models;

/// <summary>
/// Binds the Add/Edit Lead modal form. When LeadId is empty, SaveLead creates a new
/// lead; when it matches an existing lead, SaveLead updates that lead in place.
/// </summary>
public class LeadInputModel
{
    public string LeadId { get; set; } = "";
    public string LeadName { get; set; } = "";
    public string CompanyName { get; set; } = "";
    public string CompanyCategory { get; set; } = "";
    public string CompanySubCategory { get; set; } = "";
    public string MobileNumber { get; set; } = "";
    public string Email { get; set; } = "";
    public string Designation { get; set; } = "";
    public string Location { get; set; } = "";
    public string Address { get; set; } = "";
    public string City { get; set; } = "";
    public string State { get; set; } = "";
    public string Country { get; set; } = "";
    public string Source { get; set; } = "";
    public string LeadStatus { get; set; } = "";
    public string AssignedTo { get; set; } = "";
    public string Priority { get; set; } = "Medium";
    public string FollowUpDate { get; set; } = "";
    public string? Remarks { get; set; }
    public string? PurchaseType { get; set; }
    public int? PurchaseItemId { get; set; }
    public string? PurchaseItemName { get; set; }
    public string? PurchaseDescription { get; set; }
    public string? PurchaseFeatures { get; set; }
    public decimal? PurchasePrice { get; set; }
    public decimal? PurchaseTaxRate { get; set; }
    public decimal? PurchaseTax { get; set; }
    public decimal? PurchaseTotalPrice { get; set; }
    public string? PurchaseTaxName { get; set; }
    public string? PurchaseCategory { get; set; }
    public string? PurchaseProjectType { get; set; }
    public string? PurchasePlatform { get; set; }
    public string? PurchaseTechnologyStack { get; set; }
    public int? PurchaseQuantity { get; set; }
    public string? PurchaseDuration { get; set; }
    public string? PurchaseStartDate { get; set; }
    public string? PurchaseEndDate { get; set; }
    public string? PurchaseProductDate { get; set; }
    public string? PurchaseExpectedDeliveryDate { get; set; }
    public string? PurchaseProductAdditionalRequirements { get; set; }
    public string? PurchaseAdditionalRequirements { get; set; }
    public string? CustomRequirements { get; set; }
    public bool ProductPurchaseDetailsIncluded { get; set; }

    public Lead ToLead()
    {
        return new Lead
        {
            LeadId = LeadId,
            LeadName = LeadName,
            CompanyName = CompanyName,
            CompanyCategory = CompanyCategory,
            CompanySubCategory = CompanySubCategory,
            MobileNumber = MobileNumber,
            Email = Email,
            Designation = Designation,
            Location = Location,
            Address = Address,
            City = City,
            State = State,
            Country = Country,
            Source = Source,
            LeadStatus = LeadStatus,
            AssignedTo = AssignedTo,
            Priority = Priority,
            FollowUpDate = FollowUpDate,
            Remarks = Remarks,
            PurchaseType = PurchaseType,
            PurchaseItemId = PurchaseItemId,
            PurchaseItemName = PurchaseItemName,
            PurchaseDescription = PurchaseDescription,
            PurchaseFeatures = PurchaseFeatures,
            PurchasePrice = PurchasePrice,
            PurchaseTaxRate = PurchaseTaxRate,
            PurchaseTax = PurchaseTax,
            PurchaseTotalPrice = PurchaseTotalPrice,
            PurchaseTaxName = PurchaseTaxName,
            PurchaseCategory = PurchaseCategory,
            PurchaseProjectType = PurchaseProjectType,
            PurchasePlatform = PurchasePlatform,
            PurchaseTechnologyStack = PurchaseTechnologyStack,
            PurchaseQuantity = PurchaseQuantity,
            PurchaseDuration = PurchaseDuration,
            PurchaseStartDate = PurchaseStartDate,
            PurchaseEndDate = PurchaseEndDate,
            PurchaseProductDate = PurchaseProductDate,
            PurchaseExpectedDeliveryDate = PurchaseExpectedDeliveryDate,
            PurchaseProductAdditionalRequirements = PurchaseProductAdditionalRequirements,
            PurchaseAdditionalRequirements = PurchaseAdditionalRequirements,
            CustomRequirements = CustomRequirements
        };
    }
}
