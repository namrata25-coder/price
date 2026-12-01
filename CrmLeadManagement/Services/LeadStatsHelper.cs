using System.Security.Claims;
using CrmLeadManagement.Models;
using CrmLeadManagement.Models.Dtos;
using CrmLeadManagement.Security;
using Microsoft.EntityFrameworkCore;

namespace CrmLeadManagement.Services;

/// <summary>
/// Builds aggregated lead, portfolio, employee count, sales executive target,
/// and permanent employee salary statistics scoped to the current SaaS tenant and role.
/// </summary>
public static class LeadStatsHelper
{
    public static async Task<LeadStatsResponseDto> BuildStatsAsync(
        AppDbContext db,
        ClaimsPrincipal principal,
        LeadStatsRequest? filter = null)
    {
        filter ??= new LeadStatsRequest();
        var currentUser = PermissionChecker.GetCurrentUser(db, principal);
        bool isSuperAdmin = PermissionChecker.IsSuperAdmin(principal, currentUser);
        var scopedAdminFilter = isSuperAdmin && filter.AdminId is > 0 ? filter.AdminId : null;
        var effectiveAdminId = scopedAdminFilter ?? currentUser?.GetEffectiveAdminId();

        // 1. Load scoped leads (includes owned collections + auto-included finance entries)
        var leads = await LoadFilteredLeadsAsync(db, principal, scopedAdminFilter, filter);
        var leadSummary = BuildLeadSummary(leads);

        // 2. Portfolio counts (Product, Service, Industry)
        var (productCount, serviceCount, industryCount) =
            await LoadPortfolioCountsAsync(db, currentUser, isSuperAdmin, scopedAdminFilter);

        // 3. Employees, Sales Executive targets, and Permanent employee salaries
        var employees = await LoadScopedEmployeesAsync(db, currentUser, isSuperAdmin, scopedAdminFilter, filter);
        var salariesByEmpId = await LoadLatestSalariesAsync(db, employees);
        var invoices = await LoadScopedInvoicesAsync(db, isSuperAdmin, effectiveAdminId);

        var employeeStats = BuildEmployeeStats(employees);
        var salesExecutives = BuildSalesExecutiveDetails(
            employees, leads, salariesByEmpId, invoices, filter.Month, filter.Year);
        var permanentSalaries = BuildPermanentSalaryDetails(employees, salariesByEmpId);

        return new LeadStatsResponseDto
        {
            Success = true,
            TenantId = effectiveAdminId,
            RequestedByRole = currentUser?.Role ?? principal.FindFirst(ClaimTypes.Role)?.Value,
            LeadSummary = leadSummary,
            Leads = filter.IncludeLeadDetails ? leads : new List<Lead>(),
            ProductCount = productCount,
            ServiceCount = serviceCount,
            IndustryCount = industryCount,
            EmployeeStats = employeeStats,
            SalesExecutives = salesExecutives,
            PermanentEmployeeSalaries = permanentSalaries
        };
    }

    private static async Task<List<Lead>> LoadFilteredLeadsAsync(
        AppDbContext db,
        ClaimsPrincipal principal,
        int? scopedAdminFilter,
        LeadStatsRequest filter)
    {
        var query = LeadDataScope.ScopedLeadsQuery(db, principal, scopedAdminFilter).AsNoTracking();

        if (!string.IsNullOrWhiteSpace(filter.AssignedTo))
        {
            var assigned = filter.AssignedTo.Trim().ToLower();
            query = query.Where(l => l.AssignedTo != null && l.AssignedTo.ToLower() == assigned);
        }

        if (!string.IsNullOrWhiteSpace(filter.Status))
        {
            var status = filter.Status.Trim().ToLower();
            query = query.Where(l => l.LeadStatus != null && l.LeadStatus.ToLower() == status);
        }

        if (!string.IsNullOrWhiteSpace(filter.Priority))
        {
            var priority = filter.Priority.Trim().ToLower();
            query = query.Where(l => l.Priority != null && l.Priority.ToLower() == priority);
        }

        if (!string.IsNullOrWhiteSpace(filter.Source))
        {
            var source = filter.Source.Trim().ToLower();
            query = query.Where(l => l.Source != null && l.Source.ToLower() == source);
        }

        return await query.OrderByDescending(l => l.Id).ToListAsync();
    }

    private static LeadStatsSummaryDto BuildLeadSummary(List<Lead> leads)
    {
        var assigned = leads.Count(l => !string.IsNullOrWhiteSpace(l.AssignedTo));
        var won = leads.Count(l => string.Equals(l.LeadStatus, "Won", StringComparison.OrdinalIgnoreCase));
        var lost = leads.Count(l => string.Equals(l.LeadStatus, "Lost", StringComparison.OrdinalIgnoreCase));
        var followUps = leads.SelectMany(l => l.FollowUps ?? Enumerable.Empty<FollowUpEntry>()).ToList();

        return new LeadStatsSummaryDto
        {
            TotalLeads = leads.Count,
            AssignedLeads = assigned,
            UnassignedLeads = leads.Count - assigned,
            WonLeads = won,
            LostLeads = lost,
            OpenLeads = leads.Count - won - lost,
            TotalCalls = leads.Sum(l => l.CallHistory?.Count ?? 0),
            TotalFollowUps = followUps.Count,
            PendingFollowUps = followUps.Count(f => !string.Equals(f.Status, "Completed", StringComparison.OrdinalIgnoreCase)),
            CompletedFollowUps = followUps.Count(f => string.Equals(f.Status, "Completed", StringComparison.OrdinalIgnoreCase)),
            TotalRequirements = leads.Sum(l => l.Requirements?.Count ?? 0),
            TotalVisits = leads.Sum(l => l.Visits?.Count ?? 0),
            TotalAssignments = leads.Sum(l => l.AssignmentHistory?.Count ?? 0),
            TotalEstimations = leads.Sum(l => l.Estimations?.Count ?? 0),
            TotalQuotations = leads.Sum(l => l.Quotations?.Count ?? 0),
            TotalProposals = leads.Sum(l => l.Proposals?.Count ?? 0),
            ByStatus = GroupCount(leads.Select(l => l.LeadStatus)),
            ByPriority = GroupCount(leads.Select(l => l.Priority)),
            BySource = GroupCount(leads.Select(l => l.Source)),
            ByAssignedTo = GroupCount(leads.Select(l => l.AssignedTo))
        };
    }

    private static Dictionary<string, int> GroupCount(IEnumerable<string?> values) =>
        values
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .GroupBy(v => v!.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count());

    private static async Task<(int Products, int Services, int Industries)> LoadPortfolioCountsAsync(
        AppDbContext db,
        UserRoleEntry? currentUser,
        bool isSuperAdmin,
        int? scopedAdminFilter)
    {
        if (isSuperAdmin && scopedAdminFilter.HasValue)
        {
            var adminId = scopedAdminFilter.Value;
            var pCount = await db.Products.AsNoTracking().CountAsync(p => p.AdminId == adminId || p.AdminId == null);
            var sCount = await db.PortfolioServices.AsNoTracking().CountAsync(s => s.AdminId == adminId || s.AdminId == null);
            var iCount = await db.IndustryDemoLinks.AsNoTracking().CountAsync(i => i.AdminId == adminId || i.AdminId == null);
            return (pCount, sCount, iCount);
        }

        return (
            await ProductDataScope.Products(db, currentUser).AsNoTracking().CountAsync(),
            await ProductDataScope.Services(db, currentUser).AsNoTracking().CountAsync(),
            await ProductDataScope.IndustryLinks(db, currentUser).AsNoTracking().CountAsync()
        );
    }

    private static async Task<List<UserRoleEntry>> LoadScopedEmployeesAsync(
        AppDbContext db,
        UserRoleEntry? currentUser,
        bool isSuperAdmin,
        int? scopedAdminFilter,
        LeadStatsRequest filter)
    {
        var query = db.Users.AsNoTracking()
            .Where(u => u.Role == null || u.Role != "Super Admin");

        if (isSuperAdmin)
        {
            if (scopedAdminFilter.HasValue)
            {
                query = query.Where(u => u.AdminId == scopedAdminFilter.Value || u.Id == scopedAdminFilter.Value);
            }
        }
        else if (currentUser != null)
        {
            var effectiveAdminId = currentUser.GetEffectiveAdminId();
            bool hasAllDataAccess = PermissionChecker.IsAdmin(currentUser) ||
                (!string.IsNullOrWhiteSpace(currentUser.Role) &&
                 db.RoleMasters.Any(r => r.RoleName == currentUser.Role && r.DataAccess == "All"));

            if (hasAllDataAccess && effectiveAdminId.HasValue)
            {
                query = query.Where(u => u.AdminId == effectiveAdminId.Value || u.Id == currentUser.Id);
            }
            else
            {
                query = query.Where(u => u.Id == currentUser.Id);
            }
        }
        else
        {
            return new List<UserRoleEntry>();
        }

        if (filter.EmployeeId is > 0)
        {
            query = query.Where(u => u.Id == filter.EmployeeId.Value);
        }

        if (!string.IsNullOrWhiteSpace(filter.EmploymentType))
        {
            var empType = filter.EmploymentType.Trim().ToLower();
            query = query.Where(u => u.EmploymentType != null && u.EmploymentType.ToLower() == empType);
        }

        return await query.OrderBy(u => u.Name).ToListAsync();
    }

    private static async Task<Dictionary<int, EmployeeSalary>> LoadLatestSalariesAsync(
        AppDbContext db,
        List<UserRoleEntry> employees)
    {
        var empIds = employees.Select(e => e.Id).ToList();
        if (empIds.Count == 0) return new Dictionary<int, EmployeeSalary>();

        var salaries = await db.EmployeeSalaries.AsNoTracking()
            .Where(s => empIds.Contains(s.EmployeeId))
            .OrderByDescending(s => s.EffectiveFrom)
            .ThenByDescending(s => s.Id)
            .ToListAsync();

        return salaries
            .GroupBy(s => s.EmployeeId)
            .ToDictionary(g => g.Key, g => g.First());
    }

    private static async Task<List<WorkInvoice>> LoadScopedInvoicesAsync(
        AppDbContext db,
        bool isSuperAdmin,
        int? effectiveAdminId)
    {
        var query = db.WorkInvoices.AsNoTracking().Include(i => i.Payments).AsQueryable();
        if (effectiveAdminId.HasValue)
        {
            query = query.Where(i => i.AdminId == effectiveAdminId.Value);
        }
        else if (!isSuperAdmin)
        {
            return new List<WorkInvoice>();
        }

        return await query.ToListAsync();
    }

    private static EmployeeSummaryStatsDto BuildEmployeeStats(List<UserRoleEntry> employees)
    {
        var active = employees.Count(e => string.Equals(e.Status, "Active", StringComparison.OrdinalIgnoreCase));
        return new EmployeeSummaryStatsDto
        {
            TotalEmployeeCount = employees.Count,
            ActiveEmployeeCount = active,
            InactiveEmployeeCount = employees.Count - active,
            SalesExecutiveCount = employees.Count(e => string.Equals(e.Role, "Sales Executive", StringComparison.OrdinalIgnoreCase)),
            PermanentEmployeeCount = employees.Count(e => string.Equals(e.EmploymentType, "Permanent", StringComparison.OrdinalIgnoreCase)),
            FreelancerEmployeeCount = employees.Count(e => string.Equals(e.EmploymentType, "Freelancer", StringComparison.OrdinalIgnoreCase)),
            ByRole = GroupCount(employees.Select(e => e.Role))
        };
    }

    private static List<SalesExecutiveTargetDetailDto> BuildSalesExecutiveDetails(
        List<UserRoleEntry> employees,
        List<Lead> leads,
        Dictionary<int, EmployeeSalary> salariesByEmpId,
        List<WorkInvoice> invoices,
        int? month,
        int? year)
    {
        var executives = employees
            .Where(e => string.Equals(e.Role, "Sales Executive", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var results = new List<SalesExecutiveTargetDetailDto>(executives.Count);
        foreach (var exec in executives)
        {
            var execLeads = FilterLeadsForUser(leads, exec);
            var wonCount = execLeads.Count(l => string.Equals(l.LeadStatus, "Won", StringComparison.OrdinalIgnoreCase));
            var autoAchieved = CalculateAutoAchievedSales(execLeads, invoices, month, year);
            var effectiveAchieved = exec.AchievedTargetValue ?? autoAchieved;

            var maxTarget = exec.SalesTargetValue;
            var minTarget = exec.MinimumTargetValue;
            var completionPct = maxTarget.HasValue && maxTarget.Value > 0m
                ? decimal.Round((effectiveAchieved / maxTarget.Value) * 100m, 2, MidpointRounding.AwayFromZero)
                : 0m;

            bool isFreelancer = string.Equals(exec.EmploymentType, "Freelancer", StringComparison.OrdinalIgnoreCase);
            bool isPermanent = string.Equals(exec.EmploymentType, "Permanent", StringComparison.OrdinalIgnoreCase);

            decimal? appliedRate = null;
            decimal? estimatedCommission = null;
            if (isFreelancer)
            {
                var belowPct = exec.BelowTargetCommissionPercent ?? 8m;
                var abovePct = exec.AtOrAboveTargetCommissionPercent ?? 10m;
                appliedRate = effectiveAchieved >= (minTarget ?? 0m) ? abovePct : belowPct;
                estimatedCommission = decimal.Round(effectiveAchieved * appliedRate.Value / 100m, 2, MidpointRounding.AwayFromZero);
            }

            salariesByEmpId.TryGetValue(exec.Id, out var salary);
            PermanentEmployeeSalaryDetailDto? salaryDetail = (isPermanent || salary != null)
                ? ToSalaryDto(exec, salary)
                : null;

            results.Add(new SalesExecutiveTargetDetailDto
            {
                EmployeeId = exec.Id,
                Name = exec.Name ?? "",
                Email = exec.Email ?? "",
                Status = exec.Status ?? "Active",
                EmploymentType = exec.EmploymentType,
                IsPermanent = isPermanent,
                AssignedLeadsCount = execLeads.Count,
                WonLeadsCount = wonCount,
                MinimumTargetValue = minTarget,
                MaximumTargetValue = maxTarget,
                ManualAchievedTargetValue = exec.AchievedTargetValue,
                AutoAchievedTargetValue = autoAchieved,
                EffectiveAchievedTargetValue = effectiveAchieved,
                TargetCompletionPercent = completionPct,
                BelowTargetCommissionPercent = exec.BelowTargetCommissionPercent,
                AtOrAboveTargetCommissionPercent = exec.AtOrAboveTargetCommissionPercent,
                AppliedCommissionPercent = appliedRate,
                EstimatedCommissionAmount = estimatedCommission,
                SalaryDetail = salaryDetail
            });
        }

        return results;
    }

    private static List<PermanentEmployeeSalaryDetailDto> BuildPermanentSalaryDetails(
        List<UserRoleEntry> employees,
        Dictionary<int, EmployeeSalary> salariesByEmpId)
    {
        return employees
            .Where(e => string.Equals(e.EmploymentType, "Permanent", StringComparison.OrdinalIgnoreCase) ||
                        salariesByEmpId.ContainsKey(e.Id))
            .Select(e =>
            {
                salariesByEmpId.TryGetValue(e.Id, out var salary);
                return ToSalaryDto(e, salary);
            })
            .ToList();
    }

    private static PermanentEmployeeSalaryDetailDto ToSalaryDto(UserRoleEntry employee, EmployeeSalary? salary)
    {
        var basic = salary?.BasicSalary ?? 0m;
        var allowances = salary?.Allowances ?? 0m;
        var deductions = salary?.Deductions ?? 0m;

        return new PermanentEmployeeSalaryDetailDto
        {
            EmployeeId = employee.Id,
            Name = employee.Name ?? "",
            Email = employee.Email ?? "",
            Role = employee.Role ?? "",
            Status = employee.Status ?? "Active",
            EmploymentType = employee.EmploymentType,
            HasSalaryRecord = salary != null,
            BasicSalary = basic,
            Allowances = allowances,
            Deductions = deductions,
            NetSalary = basic + allowances - deductions,
            EffectiveFrom = salary?.EffectiveFrom,
            PaymentMethod = salary?.PaymentMethod,
            Notes = salary?.Notes
        };
    }

    private static List<Lead> FilterLeadsForUser(List<Lead> leads, UserRoleEntry user)
    {
        var name = (user.Name ?? "").Trim();
        var email = (user.Email ?? "").Trim();
        return leads.Where(l =>
            (!string.IsNullOrEmpty(name) && string.Equals(l.AssignedTo?.Trim(), name, StringComparison.OrdinalIgnoreCase)) ||
            (!string.IsNullOrEmpty(email) && string.Equals(l.AssignedTo?.Trim(), email, StringComparison.OrdinalIgnoreCase)))
            .ToList();
    }

    private static decimal CalculateAutoAchievedSales(
        List<Lead> assignedLeads,
        List<WorkInvoice> invoices,
        int? month,
        int? year)
    {
        if (assignedLeads.Count == 0 || invoices.Count == 0) return 0m;

        var leadIds = assignedLeads
            .Select(l => l.LeadId)
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var leadNames = assignedLeads
            .Select(l => l.LeadName)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        decimal total = 0m;
        foreach (var inv in invoices)
        {
            bool matchesLead = (!string.IsNullOrWhiteSpace(inv.ClientId) && leadIds.Contains(inv.ClientId.Trim())) ||
                               (!string.IsNullOrWhiteSpace(inv.ClientName) && leadNames.Contains(inv.ClientName.Trim()));
            if (!matchesLead) continue;

            if (inv.Payments != null && inv.Payments.Count > 0)
            {
                foreach (var p in inv.Payments)
                {
                    if (MatchesPeriod(p.PaymentDate, month, year))
                    {
                        total += p.Amount;
                    }
                }
            }
            else if (inv.PaidAmount > 0)
            {
                var dateStr = !string.IsNullOrWhiteSpace(inv.PaymentDate) ? inv.PaymentDate : inv.InvoiceDate;
                if (MatchesPeriod(dateStr, month, year))
                {
                    total += inv.PaidAmount;
                }
            }
        }

        return total;
    }

    private static bool MatchesPeriod(string? dateStr, int? month, int? year)
    {
        if (!month.HasValue && !year.HasValue) return true;
        if (!DateTime.TryParse(dateStr, out var parsed)) return false;
        if (month.HasValue && parsed.Month != month.Value) return false;
        if (year.HasValue && parsed.Year != year.Value) return false;
        return true;
    }
}
