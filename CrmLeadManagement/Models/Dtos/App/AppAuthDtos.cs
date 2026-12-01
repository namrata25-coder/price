using CrmLeadManagement.Models;

namespace CrmLeadManagement.Models.Dtos.App;

/// <summary>Request payload for unified login (SuperAdmin, Admin, and User)</summary>
public class AppLoginRequest
{
    public string? Email { get; set; }
    public string? Username { get; set; }
    public string? UserId { get; set; }
    public string Password { get; set; } = "";
    public string? DeviceId { get; set; }
}

/// <summary>Response payload for unified login</summary>
public class AppLoginResponse
{
    public bool Success { get; set; } = true;
    public string Message { get; set; } = "Login successful.";
    public string Token { get; set; } = "";
    public string TokenType { get; set; } = "Bearer";
    public DateTime ExpiresAt { get; set; }
    public AppUserProfileDto User { get; set; } = new();
}

/// <summary>Unified user profile DTO (SuperAdmin, Admin, User)</summary>
public class AppUserProfileDto
{
    public int Id { get; set; }
    public string? Name { get; set; }
    public string? Email { get; set; }
    public string? Role { get; set; }
    public string UserType { get; set; } = "User"; // "SuperAdmin", "Admin", or "User"
    public string DashboardRoute { get; set; } = "/Lead/List";
    public bool MustChangePassword { get; set; }

    // SaaS Multi-tenancy context
    public int? TenantId { get; set; }
    public string? AdminCode { get; set; }
    public string? CompanyName { get; set; }
    public string? DataAccess { get; set; } // "All" or "OnlyAssigned"

    public List<string> PermittedModules { get; set; } = new();
    public List<ModulePermissionItem> Permissions { get; set; } = new();
}

/// <summary>Request payload for mobile app password change</summary>
public class AppChangePasswordRequest
{
    public string OldPassword { get; set; } = "";
    public string NewPassword { get; set; } = "";
}

/// <summary>Request payload for mobile app registration</summary>
public class AppRegisterRequest
{
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public string Password { get; set; } = "";
}

/// <summary>Error payload for mobile app API failures</summary>
public class AppApiError
{
    public string Message { get; set; } = "";
    public string? Detail { get; set; }
}
