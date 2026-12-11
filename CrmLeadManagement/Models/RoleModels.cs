using System.Text.Json;
using System.Text.Json.Serialization;

namespace CrmLeadManagement.Models;

/// <summary>
/// Represents a single permission row in the Roles &amp; Permissions matrix.
/// </summary>
public class ModulePermissionItem
{
    public string Section { get; set; } = ""; // LEADS, FINANCE, PROJECTS, REPORTS, SETTINGS
    public string Module { get; set; } = "";  // e.g. Lead List, Assigned Leads, etc.
    
    // View
    public bool HasView { get; set; } = true;
    public bool View { get; set; } = false;

    // Create
    public bool HasCreate { get; set; } = true;
    public bool Create { get; set; } = false;

    // Edit
    public bool HasEdit { get; set; } = true;
    public bool Edit { get; set; } = false;

    // Delete
    public bool HasDelete { get; set; } = true;
    public bool Delete { get; set; } = false;

    // Extra action (e.g., Assign, Send, Approve, Download, Export)
    public string? ExtraName { get; set; } = null;
    public bool Extra { get; set; } = false;

    // Row-level All helper
    [JsonIgnore]
    public bool IsAllChecked
    {
        get
        {
            if (HasView && !View) return false;
            if (HasCreate && !Create) return false;
            if (HasEdit && !Edit) return false;
            if (HasDelete && !Delete) return false;
            if (!string.IsNullOrWhiteSpace(ExtraName) && !Extra) return false;
            return true;
        }
    }
}

/// <summary>
/// Database entity storing role master configuration and permissions JSON.
/// </summary>
public class RoleMaster
{
    public int Id { get; set; }
    public string RoleName { get; set; } = "";
    public string? Description { get; set; } = "";
    public bool IsSystem { get; set; } = false;
    public string DataAccess { get; set; } = "OnlyAssigned"; // "All" or "OnlyAssigned"
    public string PermissionsJson { get; set; } = "[]";

    /// <summary>
    /// Modules that did not exist in older saved roles. When a saved role has no entry for one of these,
    /// its ticks are copied from the module it used to share permissions with, so existing users keep the
    /// same access after the new rows were added to the Roles &amp; Permissions page.
    /// (HR / Payroll rows have no parent: for old roles they start unticked until the admin ticks them.)
    /// </summary>
    private static readonly Dictionary<string, string> InheritFromWhenMissing = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Service"] = "Product",
        ["Industry"] = "Product",
    };

    public List<ModulePermissionItem> GetPermissions()
    {
        if (string.IsNullOrWhiteSpace(PermissionsJson))
            return RoleStore.GetDefaultMatrixTemplate();

        try
        {
            var list = JsonSerializer.Deserialize<List<ModulePermissionItem>>(PermissionsJson);
            if (list == null || list.Count == 0)
                return RoleStore.GetDefaultMatrixTemplate();

            // Re-merge with standard matrix template to ensure all standard modules & Extra names are up to date.
            // GroupBy guards against a saved JSON that contains the same module twice (ToDictionary would throw).
            var template = RoleStore.GetDefaultMatrixTemplate();
            var dict = list
                .Where(x => !string.IsNullOrWhiteSpace(x.Module))
                .GroupBy(x => x.Module, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            foreach (var item in template)
            {
                if (!dict.TryGetValue(item.Module, out var existing) &&
                    InheritFromWhenMissing.TryGetValue(item.Module, out var parentModule))
                {
                    dict.TryGetValue(parentModule, out existing);
                }

                if (existing is null)
                    continue; // brand-new module: stays unticked until the admin ticks it

                item.View = item.HasView && existing.View;
                item.Create = item.HasCreate && existing.Create;
                item.Edit = item.HasEdit && existing.Edit;
                item.Delete = item.HasDelete && existing.Delete;
                item.Extra = !string.IsNullOrWhiteSpace(item.ExtraName) && existing.Extra;
            }
            return template;
        }
        catch
        {
            return RoleStore.GetDefaultMatrixTemplate();
        }
    }

    public void SetPermissions(List<ModulePermissionItem> items)
    {
        PermissionsJson = JsonSerializer.Serialize(items);
    }
}

/// <summary>
/// DTO for saving permissions for a role.
/// </summary>
public class SaveRolePermissionsDto
{
    public string RoleName { get; set; } = "";
    public string DataAccess { get; set; } = "OnlyAssigned"; // "All" or "OnlyAssigned"
    public List<ModulePermissionItem> Permissions { get; set; } = new();
}

/// <summary>
/// DTO for creating a new role.
/// </summary>
public class CreateRoleDto
{
    public string RoleName { get; set; } = "";
    public string? Description { get; set; } = "";
    public string? CopyFromRole { get; set; } = "";
    public string DataAccess { get; set; } = "OnlyAssigned";
}

/// <summary>
/// DTO for creating a user and optionally a role from Team & Role page.
/// </summary>
public class CreateUserWithRoleDto
{
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public string Role { get; set; } = "";
    public string Password { get; set; } = "";
    public string? Status { get; set; } = "Active";
    public string? Description { get; set; } = "";
    public string? CopyFromRole { get; set; } = "";
    public string DataAccess { get; set; } = "OnlyAssigned";
}

/// <summary>
/// DTO for renaming a role.
/// </summary>
public class RenameRoleDto
{
    public string OldRoleName { get; set; } = "";
    public string NewRoleName { get; set; } = "";
}

/// <summary>
/// DTO for deleting a role.
/// </summary>
public class DeleteRoleDto
{
    public string RoleName { get; set; } = "";
    public string? ReassignToRole { get; set; } = "";
}

/// <summary>
/// View model for the Roles &amp; Permissions page.
/// </summary>
public class RolesAndPermissionsViewModel
{
    public List<RoleMaster> AllRoles { get; set; } = new();
    public RoleMaster SelectedRole { get; set; } = new();
    public List<ModulePermissionItem> Permissions { get; set; } = new();
    public int AssignedUsersCount { get; set; }
    public List<string> AssignedUserNames { get; set; } = new();
}

/// <summary>
/// Static helper and seeder for Roles and default permission templates.
/// </summary>
public static class RoleStore
{
    /// <summary>
    /// Returns the exact standard template matching the requested Roles &amp; Permissions table layout.
    /// </summary>
    public static List<ModulePermissionItem> GetDefaultMatrixTemplate()
    {
        return new List<ModulePermissionItem>
        {
            // LEADS
            new ModulePermissionItem { Section = "LEADS", Module = "Lead List", HasView = true, HasCreate = true, HasEdit = true, HasDelete = true, ExtraName = "Assign" },
            new ModulePermissionItem { Section = "LEADS", Module = "Assigned Leads", HasView = true, HasCreate = true, HasEdit = true, HasDelete = true, ExtraName = null },
            new ModulePermissionItem { Section = "LEADS", Module = "Calls", HasView = true, HasCreate = true, HasEdit = true, HasDelete = true, ExtraName = null },
            new ModulePermissionItem { Section = "LEADS", Module = "Follow-ups", HasView = true, HasCreate = true, HasEdit = true, HasDelete = true, ExtraName = null },
            new ModulePermissionItem { Section = "LEADS", Module = "Requirements", HasView = true, HasCreate = true, HasEdit = true, HasDelete = true, ExtraName = null },

            // FINANCE
            new ModulePermissionItem { Section = "FINANCE", Module = "Estimation", HasView = true, HasCreate = true, HasEdit = true, HasDelete = true, ExtraName = null },
            new ModulePermissionItem { Section = "FINANCE", Module = "Quotation", HasView = true, HasCreate = true, HasEdit = true, HasDelete = true, ExtraName = null },
            new ModulePermissionItem { Section = "FINANCE", Module = "Proposal", HasView = true, HasCreate = true, HasEdit = true, HasDelete = true, ExtraName = null },
            new ModulePermissionItem { Section = "FINANCE", Module = "Invoice", HasView = true, HasCreate = true, HasEdit = true, HasDelete = true, ExtraName = "Send" },
            new ModulePermissionItem { Section = "FINANCE", Module = "Expenses", HasView = true, HasCreate = true, HasEdit = true, HasDelete = true, ExtraName = "Approve" },
            new ModulePermissionItem { Section = "FINANCE", Module = "Payment", HasView = true, HasCreate = true, HasEdit = true, HasDelete = true, ExtraName = null },

            // PORTFOLIO MANAGEMENT
            new ModulePermissionItem { Section = "PORTFOLIO MANAGEMENT", Module = "Product", HasView = true, HasCreate = true, HasEdit = true, HasDelete = true, ExtraName = null },
            new ModulePermissionItem { Section = "PORTFOLIO MANAGEMENT", Module = "Service", HasView = true, HasCreate = true, HasEdit = true, HasDelete = true, ExtraName = null },
            new ModulePermissionItem { Section = "PORTFOLIO MANAGEMENT", Module = "Industry", HasView = true, HasCreate = true, HasEdit = true, HasDelete = true, ExtraName = null },

            // HR  (Extra column: "Approve" / "View All" = may see and manage every employee's records,
            //      without it the user only sees and manages their own)
            new ModulePermissionItem { Section = "HR", Module = "Leaves", HasView = true, HasCreate = true, HasEdit = true, HasDelete = true, ExtraName = "Approve" },
            new ModulePermissionItem { Section = "HR", Module = "Attendance", HasView = true, HasCreate = true, HasEdit = true, HasDelete = true, ExtraName = "View All" },
            new ModulePermissionItem { Section = "HR", Module = "Shift Roster", HasView = true, HasCreate = true, HasEdit = true, HasDelete = true, ExtraName = "View All" },
            new ModulePermissionItem { Section = "HR", Module = "Holiday", HasView = true, HasCreate = false, HasEdit = false, HasDelete = false, ExtraName = null },
            new ModulePermissionItem { Section = "HR", Module = "Appreciation", HasView = true, HasCreate = false, HasEdit = false, HasDelete = false, ExtraName = null },

            // PAYROLL
            new ModulePermissionItem { Section = "PAYROLL", Module = "Payroll", HasView = true, HasCreate = true, HasEdit = true, HasDelete = true, ExtraName = null },
            new ModulePermissionItem { Section = "PAYROLL", Module = "Overtime Request", HasView = true, HasCreate = true, HasEdit = true, HasDelete = true, ExtraName = "Approve" },

            // PROJECTS
            new ModulePermissionItem { Section = "PROJECTS", Module = "Project", HasView = true, HasCreate = true, HasEdit = true, HasDelete = true, ExtraName = null },
            new ModulePermissionItem { Section = "PROJECTS", Module = "Milestone", HasView = true, HasCreate = true, HasEdit = true, HasDelete = true, ExtraName = "Approve" },
            new ModulePermissionItem { Section = "PROJECTS", Module = "Task", HasView = true, HasCreate = true, HasEdit = true, HasDelete = true, ExtraName = "Assign" },
            new ModulePermissionItem { Section = "PROJECTS", Module = "Timesheet", HasView = true, HasCreate = true, HasEdit = true, HasDelete = true, ExtraName = "Approve" },
            new ModulePermissionItem { Section = "PROJECTS", Module = "Note", HasView = true, HasCreate = true, HasEdit = true, HasDelete = true, ExtraName = null },
            new ModulePermissionItem { Section = "PROJECTS", Module = "File", HasView = true, HasCreate = true, HasEdit = false, HasDelete = true, ExtraName = "Download" },
            new ModulePermissionItem { Section = "PROJECTS", Module = "Member", HasView = true, HasCreate = true, HasEdit = true, HasDelete = true, ExtraName = null },

            // REPORTS
            new ModulePermissionItem { Section = "REPORTS", Module = "Report", HasView = true, HasCreate = false, HasEdit = false, HasDelete = false, ExtraName = "Export" },

            // SETTINGS
            new ModulePermissionItem { Section = "SETTINGS", Module = "Lead Status/Source", HasView = true, HasCreate = true, HasEdit = true, HasDelete = true, ExtraName = null },
            new ModulePermissionItem { Section = "SETTINGS", Module = "Users & Roles", HasView = true, HasCreate = true, HasEdit = true, HasDelete = true, ExtraName = null },
            new ModulePermissionItem { Section = "SETTINGS", Module = "Follow-up Settings", HasView = true, HasCreate = true, HasEdit = true, HasDelete = true, ExtraName = null },
            new ModulePermissionItem { Section = "SETTINGS", Module = "Roles & Permissions", HasView = true, HasCreate = true, HasEdit = true, HasDelete = true, ExtraName = null }
        };
    }

    /// <summary>
    /// Creates the predefined permissions specifically configured for "Sales Executive"
    /// exactly matching the prompt's ASCII diagram!
    /// </summary>
    public static List<ModulePermissionItem> GetSalesExecutivePermissions()
    {
        var list = GetDefaultMatrixTemplate();
        foreach (var item in list)
        {
            switch (item.Module)
            {
                case "Lead List":
                    item.View = true; item.Create = true; item.Edit = true; item.Delete = false; item.Extra = false;
                    break;
                case "Assigned Leads":
                    item.View = true; item.Create = false; item.Edit = true; item.Delete = false;
                    break;
                case "Calls":
                    item.View = true; item.Create = true; item.Edit = false; item.Delete = false;
                    break;
                case "Follow-ups":
                    item.View = true; item.Create = true; item.Edit = true; item.Delete = false;
                    break;
                case "Requirements":
                    item.View = true; item.Create = true; item.Edit = false; item.Delete = false;
                    break;

                case "Estimation":
                    item.View = true; item.Create = true; item.Edit = true; item.Delete = false;
                    break;
                case "Quotation":
                    item.View = true; item.Create = true; item.Edit = true; item.Delete = false;
                    break;
                case "Proposal":
                    item.View = true; item.Create = true; item.Edit = true; item.Delete = false;
                    break;
                case "Product":
                case "Service":
                case "Industry":
                    item.View = true; item.Create = true; item.Edit = true; item.Delete = false;
                    break;
                case "Invoice":
                    item.View = true; item.Create = true; item.Edit = true; item.Delete = false; item.Extra = false;
                    break;
                case "Expenses":
                case "Payment":
                    item.View = true; item.Create = true; item.Edit = true; item.Delete = false; item.Extra = false;
                    break;

                case "Project":
                    item.View = true; item.Create = true; item.Edit = true; item.Delete = false;
                    break;
                case "Milestone":
                    item.View = true; item.Create = false; item.Edit = true; item.Delete = false; item.Extra = false;
                    break;
                case "Task":
                    item.View = true; item.Create = true; item.Edit = true; item.Delete = false; item.Extra = false;
                    break;
                case "Timesheet":
                    item.View = true; item.Create = true; item.Edit = true; item.Delete = false; item.Extra = false;
                    break;
                case "Note":
                    item.View = true; item.Create = true; item.Edit = true; item.Delete = false;
                    break;
                case "File":
                    item.View = true; item.Create = true; item.Delete = false; item.Extra = true; // Download is checked!
                    break;
                case "Member":
                    item.View = true; item.Create = false; item.Edit = false; item.Delete = false;
                    break;

                // HR – self service: only their own records (Extra/Approve stays off)
                case "Leaves":
                case "Attendance":
                    item.View = true; item.Create = true; item.Edit = true; item.Delete = false; item.Extra = false;
                    break;
                case "Shift Roster":
                    item.View = true; item.Create = false; item.Edit = false; item.Delete = false; item.Extra = false;
                    break;
                case "Holiday":
                case "Appreciation":
                    item.View = true;
                    break;

                // PAYROLL
                case "Payroll":
                    item.View = false; item.Create = false; item.Edit = false; item.Delete = false;
                    break;
                case "Overtime Request":
                    item.View = true; item.Create = true; item.Edit = true; item.Delete = false; item.Extra = false;
                    break;

                case "Report":
                    item.View = true; item.Extra = false;
                    break;

                case "Lead Status/Source":
                case "Users & Roles":
                case "Follow-up Settings":
                case "Roles & Permissions":
                    item.View = false; item.Create = false; item.Edit = false; item.Delete = false;
                    break;
            }
        }
        return list;
    }

    /// <summary>
    /// Creates the predefined permissions for "Sales Manager".
    /// </summary>
    public static List<ModulePermissionItem> GetSalesManagerPermissions()
    {
        var list = GetDefaultMatrixTemplate();
        foreach (var item in list)
        {
            if (item.Section == "LEADS" || item.Section == "FINANCE" || item.Section == "PORTFOLIO MANAGEMENT")
            {
                item.View = true; item.Create = true; item.Edit = true; item.Delete = true;
                item.Extra = true;
            }
            else if (item.Section == "PROJECTS")
            {
                item.View = true; item.Create = true; item.Edit = true; item.Delete = false;
                item.Extra = true;
            }
            else if (item.Section == "REPORTS")
            {
                item.View = true; item.Extra = true;
            }
            else if (item.Section == "SETTINGS")
            {
                item.View = true; item.Create = true; item.Edit = true; item.Delete = false;
            }
            else if (item.Section == "HR")
            {
                // Manager sees every employee, approves leaves, but cannot delete HR records
                item.View = true; item.Create = item.HasCreate; item.Edit = item.HasEdit; item.Delete = false;
                item.Extra = !string.IsNullOrWhiteSpace(item.ExtraName);
            }
            else if (item.Section == "PAYROLL")
            {
                if (item.Module == "Overtime Request")
                {
                    item.View = true; item.Create = true; item.Edit = true; item.Delete = false;
                    item.Extra = true; // Approve
                }
                else
                {
                    item.View = true; item.Create = false; item.Edit = false; item.Delete = false;
                }
            }
        }
        return list;
    }

    /// <summary>
    /// Creates the predefined permissions for "Admin" (full access to all).
    /// </summary>
    public static List<ModulePermissionItem> GetAdminPermissions()
    {
        var list = GetDefaultMatrixTemplate();
        foreach (var item in list)
        {
            if (item.HasView) item.View = true;
            if (item.HasCreate) item.Create = true;
            if (item.HasEdit) item.Edit = true;
            if (item.HasDelete) item.Delete = true;
            if (!string.IsNullOrWhiteSpace(item.ExtraName)) item.Extra = true;
        }
        return list;
    }

    /// <summary>
    /// Creates the predefined permissions for "Telecaller".
    /// </summary>
    public static List<ModulePermissionItem> GetTelecallerPermissions()
    {
        var list = GetDefaultMatrixTemplate();
        foreach (var item in list)
        {
            if (item.Module == "Lead List" || item.Module == "Assigned Leads" || item.Module == "Calls" || item.Module == "Follow-ups" || item.Module == "Requirements")
            {
                item.View = true; item.Create = true; item.Edit = true; item.Delete = false;
            }
            else if (item.Section == "PORTFOLIO MANAGEMENT" || item.Module == "Product")
            {
                item.View = true; item.Create = false; item.Edit = false; item.Delete = false; item.Extra = false;
            }
            else if (item.Module == "Leaves" || item.Module == "Attendance" || item.Module == "Overtime Request")
            {
                // Self service: own records only (Extra/Approve off)
                item.View = true; item.Create = true; item.Edit = true; item.Delete = false; item.Extra = false;
            }
            else if (item.Module == "Shift Roster" || item.Module == "Holiday" || item.Module == "Appreciation")
            {
                item.View = true; item.Create = false; item.Edit = false; item.Delete = false; item.Extra = false;
            }
            else
            {
                item.View = false; item.Create = false; item.Edit = false; item.Delete = false; item.Extra = false;
            }
        }
        return list;
    }

    /// <summary>
    /// Seed initial roles if RoleMasters is empty.
    /// </summary>
    public static void SeedIfEmpty(AppDbContext db)
    {
        if (!db.RoleMasters.Any())
        {
            var salesExec = new RoleMaster
            {
                RoleName = "Sales Executive",
                Description = "Standard sales team member handling assigned leads, follow-ups, and quotations.",
                IsSystem = false,
                DataAccess = "OnlyAssigned"
            };
            salesExec.SetPermissions(GetSalesExecutivePermissions());

            var salesMgr = new RoleMaster
            {
                RoleName = "Sales Manager",
                Description = "Sales manager with access to all records, approval workflows, and assignments.",
                IsSystem = false,
                DataAccess = "All"
            };
            salesMgr.SetPermissions(GetSalesManagerPermissions());

            var admin = new RoleMaster
            {
                RoleName = "Admin",
                Description = "System Administrator with unrestricted access to all modules and configurations.",
                IsSystem = true,
                DataAccess = "All"
            };
            admin.SetPermissions(GetAdminPermissions());

            var telecaller = new RoleMaster
            {
                RoleName = "Telecaller",
                Description = "Focused on calling leads, recording requirements, and follow-ups.",
                IsSystem = false,
                DataAccess = "OnlyAssigned"
            };
            telecaller.SetPermissions(GetTelecallerPermissions());

            var superAdmin = new RoleMaster
            {
                RoleName = "Super Admin",
                Description = "Primary administrative authority with complete system, user, and security management privileges.",
                IsSystem = true,
                DataAccess = "All"
            };
            superAdmin.SetPermissions(GetAdminPermissions());

            db.RoleMasters.AddRange(superAdmin, salesExec, salesMgr, admin, telecaller);
            db.SaveChanges();
        }
        else if (!db.RoleMasters.Any(r => r.RoleName == "Super Admin"))
        {
            var superAdmin = new RoleMaster
            {
                RoleName = "Super Admin",
                Description = "Primary administrative authority with complete system, user, and security management privileges.",
                IsSystem = true,
                DataAccess = "All"
            };
            superAdmin.SetPermissions(GetAdminPermissions());
            db.RoleMasters.Add(superAdmin);
            db.SaveChanges();
        }
    }
}
