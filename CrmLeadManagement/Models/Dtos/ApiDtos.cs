using System.Text.Json.Serialization;

namespace CrmLeadManagement.Models.Dtos;

/// <summary>Generic error payload returned by the API on failure (400/404/500).</summary>
public class ApiError
{
    public string Message { get; set; } = "";
    public string? Detail { get; set; }
}

/// <summary>Body for POST /api/leads/{id}/calls and POST /api/leads/{id}/call-details</summary>
public class AddCallRequest
{
    public string CallDate { get; set; } = "";
    public string CallTime { get; set; } = "";
    public string CallType { get; set; } = "Outgoing";
    public string CallStatus { get; set; } = "";
    public string Duration { get; set; } = "";
    public string? Notes { get; set; }
    public string? Remark { get; set; }
    public string? Remarks { get; set; }
}

/// <summary>Body for POST /api/leads/{id}/followups</summary>
public class AddFollowUpRequest
{
    public string FollowUpDate { get; set; } = "";
    public string? NextFollowUpDate { get; set; }
    public string FollowUpTime { get; set; } = "";
    public string FollowUpType { get; set; } = "Call";
    public string Status { get; set; } = "";
    public string? Remarks { get; set; }
}

/// <summary>Body for POST /api/leads/{id}/visits</summary>
public class AddVisitRequest
{
    public string VisitDate { get; set; } = "";
    public string VisitTime { get; set; } = "";
    public string VisitLocation { get; set; } = "";
    public string? Employee { get; set; }
    public string? Conversation { get; set; }
    public string? Outcome { get; set; } = "Interested";
    public string? Remarks { get; set; }
}

/// <summary>Body for POST /api/leads/{id}/requirements (JSON, no image). Use the multipart
/// endpoint (same route, multipart/form-data) if an image needs to be uploaded.</summary>
public class AddRequirementRequest
{
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Priority { get; set; } = "";
    public string ExpectedDate { get; set; } = "";
    public string Budget { get; set; } = "";
    public string Status { get; set; } = "New";
}

/// <summary>Body for POST /api/leads/{id}/assign</summary>
public class AssignLeadRequest
{
    public string AssignedEmployee { get; set; } = "";
    public string AssignmentDate { get; set; } = "";
    public string? Remarks { get; set; }
}

/// <summary>Body for POST/DELETE on Settings lookup lists (status / source values).</summary>
public class LookupValueRequest
{
    public string Value { get; set; } = "";
}

/// <summary>A single Item/Service row used in Estimation and Quotation API requests.</summary>
public class FinanceLineItemRequest
{
    public string ItemName { get; set; } = "";
    public string Quantity { get; set; } = "";
    public string Rate { get; set; } = "";
}

/// <summary>Body for POST/PUT /api/leads/{id}/estimations</summary>
public class EstimationRequest
{
    public string Date { get; set; } = "";
    public string ProjectRequirement { get; set; } = "";
    public List<FinanceLineItemRequest> Items { get; set; } = new();
    public string Discount { get; set; } = "0";
    public string Tax { get; set; } = "0";
    public string ValidUntil { get; set; } = "";
    public string TermsConditions { get; set; } = "";
    public string Notes { get; set; } = "";
    public string Status { get; set; } = "Draft";
}

/// <summary>Body for POST/PUT /api/leads/{id}/quotations</summary>
public class QuotationRequest
{
    public string Date { get; set; } = "";
    public string ProjectRequirement { get; set; } = "";
    public List<FinanceLineItemRequest> Items { get; set; } = new();
    public string Discount { get; set; } = "0";
    public string Tax { get; set; } = "0";
    public string ValidUntil { get; set; } = "";
    public string TermsConditions { get; set; } = "";
    public string Notes { get; set; } = "";
    public string Status { get; set; } = "Draft";
}

/// <summary>Body for POST/PUT /api/leads/{id}/proposals</summary>
public class ProposalRequest
{
    public string Date { get; set; } = "";
    public string ProjectRequirement { get; set; } = "";
    public string Title { get; set; } = "";
    public string ScopeOfWork { get; set; } = "";
    public string Description { get; set; } = "";
    public string Deliverables { get; set; } = "";
    public string Timeline { get; set; } = "";
    public string Budget { get; set; } = "";
    public string TermsConditions { get; set; } = "";
    public string Notes { get; set; } = "";
    public string Status { get; set; } = "Draft";
}

/// <summary>Summary of lead counts overall, by assignment, by status, and by priority.</summary>
public class LeadCountSummaryDto
{
    public int Count => Total;
    public int Total { get; set; }
    public int Assigned { get; set; }
    public int Unassigned { get; set; }
    public Dictionary<string, int> ByStatus { get; set; } = new();
    public Dictionary<string, int> ByPriority { get; set; } = new();
}

/// <summary>Optional request/filter payload for GET or POST /api/leads/stats.</summary>
public class LeadStatsRequest
{
    public string? AssignedTo { get; set; }
    public string? Status { get; set; }
    public string? Priority { get; set; }
    public string? Source { get; set; }
    public int? EmployeeId { get; set; }
    public string? EmploymentType { get; set; }
    public int? AdminId { get; set; }
    public int? Month { get; set; }
    public int? Year { get; set; }
    public bool IncludeLeadDetails { get; set; } = true;
}

/// <summary>Combined response payload for GET/POST /api/leads/stats.</summary>
public class LeadStatsResponseDto
{
    public bool Success { get; set; } = true;
    public int? TenantId { get; set; }
    public string? RequestedByRole { get; set; }
    public LeadStatsSummaryDto LeadSummary { get; set; } = new();
    public List<Lead> Leads { get; set; } = new();
    public int ProductCount { get; set; }
    public int ServiceCount { get; set; }
    public int IndustryCount { get; set; }
    public EmployeeSummaryStatsDto EmployeeStats { get; set; } = new();
    public List<SalesExecutiveTargetDetailDto> SalesExecutives { get; set; } = new();
    public List<PermanentEmployeeSalaryDetailDto> PermanentEmployeeSalaries { get; set; } = new();
    public List<FreelancerLeadStatDto> FreelancerStatistics { get; set; } = new();
}

/// <summary>Aggregated metrics across all visible leads, activities, and finance entries.</summary>
public class LeadStatsSummaryDto
{
    public int TotalLeads { get; set; }
    public int AssignedLeads { get; set; }
    public int UnassignedLeads { get; set; }
    public int WonLeads { get; set; }
    public int LostLeads { get; set; }
    public int OpenLeads { get; set; }
    public int EligibleLeadCount { get; set; }
    public decimal TotalEligibleLeadValue { get; set; }
    public int TotalCalls { get; set; }
    public int TotalFollowUps { get; set; }
    public int PendingFollowUps { get; set; }
    public int CompletedFollowUps { get; set; }
    public int TotalRequirements { get; set; }
    public int TotalVisits { get; set; }
    public int TotalAssignments { get; set; }
    public int TotalEstimations { get; set; }
    public int TotalQuotations { get; set; }
    public int TotalProposals { get; set; }
    public Dictionary<string, int> ByStatus { get; set; } = new();
    public Dictionary<string, int> ByPriority { get; set; } = new();
    public Dictionary<string, int> BySource { get; set; } = new();
    public Dictionary<string, int> ByAssignedTo { get; set; } = new();
}

/// <summary>Employee counts broken down by status, employment type, and role.</summary>
public class EmployeeSummaryStatsDto
{
    public int TotalEmployeeCount { get; set; }
    public int ActiveEmployeeCount { get; set; }
    public int InactiveEmployeeCount { get; set; }
    public int SalesExecutiveCount { get; set; }
    public int PermanentEmployeeCount { get; set; }
    public int FreelancerEmployeeCount { get; set; }
    public Dictionary<string, int> ByRole { get; set; } = new();
}

/// <summary>Sales executive lead summary, monthly target, commission, and financial metrics (Freelancer fields only for Freelancers; SalaryDetail for Permanent).</summary>
public class SalesExecutiveTargetDetailDto
{
    public int EmployeeId { get; set; }
    public string EmployeeName { get; set; } = "";
    public string Email { get; set; } = "";
    public string Status { get; set; } = "Active";
    public string? EmploymentType { get; set; }
    public bool IsPermanent { get; set; }
    public int TotalAssignedLeads { get; set; }
    public int ConvertedLeads { get; set; }
    public int PendingLeads { get; set; }
    public int LostLeads { get; set; }
    public int EligibleLeadCount { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? MonthlyMinimumTarget { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? MonthlyMaximumTarget { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? AchievedTarget { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? BelowTargetCommissionPercent { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? AtOrAboveTargetCommissionPercent { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? ExpectedValue { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? ExpectedSalary { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? TotalValue { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? RemainingValue { get; set; }

    public PermanentEmployeeSalaryDetailDto? SalaryDetail { get; set; }
    public List<SalesExecutiveLeadDetailDto> Leads { get; set; } = new();
}

/// <summary>Lead detail item attached to an employee inside SalesExecutives.</summary>
public class SalesExecutiveLeadDetailDto
{
    public int Id { get; set; }
    public string LeadId { get; set; } = "";
    public string LeadName { get; set; } = "";
    public string? CompanyName { get; set; }
    public string? MobileNumber { get; set; }
    public string? Email { get; set; }
    public string? Location { get; set; }
    public string? LeadStatus { get; set; }
    public string? Priority { get; set; }
    public string? Source { get; set; }
    public string? AssignedTo { get; set; }
    public string? CreatedDate { get; set; }
    public string? AssignedDate { get; set; }
    public string? FollowUpDate { get; set; }
    public decimal RequirementBudget { get; set; }
    public List<RequirementEntry> Requirements { get; set; } = new();
}

/// <summary>Salary details for a permanent employee.</summary>
public class PermanentEmployeeSalaryDetailDto
{
    public int EmployeeId { get; set; }
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public string Role { get; set; } = "";
    public string Status { get; set; } = "Active";
    public string? EmploymentType { get; set; }
    public bool HasSalaryRecord { get; set; }
    public decimal BasicSalary { get; set; }
    public decimal Allowances { get; set; }
    public decimal Deductions { get; set; }
    public decimal NetSalary { get; set; }
    public DateTime? EffectiveFrom { get; set; }
    public string? PaymentMethod { get; set; }
    public string? Notes { get; set; }
}

/// <summary>Financial metrics for a Freelancer Sales Executive: total requirement budget, 10% expected salary, earned value, and remaining balance.</summary>
public class FreelancerLeadStatDto
{
    public int EmployeeId { get; set; }
    public string EmployeeName { get; set; } = "";
    public string EmploymentType { get; set; } = "Freelancer";
    public decimal ExpectedValue { get; set; }
    public decimal ExpectedSalary { get; set; }
    public decimal TotalValue { get; set; }
    public decimal RemainingValue { get; set; }
}
