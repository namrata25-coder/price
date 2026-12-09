using System.Text.Json.Serialization;

namespace CrmLeadManagement.Models.Dtos.App;

/// <summary>Request body for POST /api/v1/app/company-subcategories and POST /api/leads/company-subcategories.</summary>
public class AddCompanySubCategoryRequest
{
    /// <summary>Existing company category (from the Industry catalog), e.g. "Restaurant".</summary>
    [JsonPropertyName("categoryName")]
    public string CategoryName { get; set; } = "";

    /// <summary>New sub-category name to add under the category, e.g. "Cafe".</summary>
    [JsonPropertyName("subCategoryName")]
    public string SubCategoryName { get; set; } = "";
}

/// <summary>A company category with its sub-categories.</summary>
public class CompanySubCategoryGroupDto
{
    [JsonPropertyName("category")]
    public string Category { get; set; } = "";

    [JsonPropertyName("subCategories")]
    public List<string> SubCategories { get; set; } = new();
}

/// <summary>Result of adding a sub-category.</summary>
public class AddCompanySubCategoryResultDto
{
    [JsonPropertyName("categoryName")]
    public string CategoryName { get; set; } = "";

    [JsonPropertyName("subCategoryName")]
    public string SubCategoryName { get; set; } = "";

    [JsonPropertyName("subCategories")]
    public List<string> SubCategories { get; set; } = new();
}
