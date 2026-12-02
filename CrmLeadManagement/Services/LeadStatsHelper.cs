using System.Globalization;
using System.Security.Claims;
using CrmLeadManagement.Models;
using CrmLeadManagement.Models.Dtos;
using CrmLeadManagement.Security;
using Microsoft.EntityFrameworkCore;

namespace CrmLeadManagement.Services;

/// <summary>
/// Builds aggregated lead, portfolio, employee count, sales executive target,
/// expected salary (minimum &amp; maximum), and permanent employee salary statistics
/// scoped to the current SaaS tenant and role.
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

        // 1. Load scoped leads (distinct by Lead.Id, with owned collections + auto-included finance entries)
        var leads = await LoadFilteredLeadsAsync(db, principal, scopedAdminFilter, filter);
        var invoices = await LoadScopedInvoicesAsync(db, isSuperAdmin, effectiveAdminId);
        var leadSummary = BuildLeadSummary(leads, invoices);

        // 2. Portfolio counts (Product, Service, Industry)
        var (productCount, serviceCount, industryCount) =
            await LoadPortfolioCountsAsync(db, currentUser, isSuperAdmin, scopedAdminFilter);

        // 3. Employees, Sales Executive targets & expected/total/remaining values, and Permanent employee salaries
        var employees = await LoadScopedEmployeesAsync(db, currentUser, isSuperAdmin, scopedAdminFilter, filter);
        var salariesByEmpId = await LoadLatestSalariesAsync(db, employees);
        var payrollTotals = await LoadEmployeePayrollTotalsAsync(
            db, employees, isSuperAdmin, effectiveAdminId, filter.Month, filter.Year);

        var employeeStats = BuildEmployeeStats(employees);
        var salesExecutives = BuildSalesExecutiveDetails(
            employees, leads, salariesByEmpId, invoices, payrollTotals, filter.Month, filter.Year);
        var permanentSalaries = BuildPermanentSalaryDetails(employees, salariesByEmpId);
        var freelancerStatistics = BuildFreelancerStatistics(employees, leads, payrollTotals);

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
            PermanentEmployeeSalaries = permanentSalaries,
            FreelancerStatistics = freelancerStatistics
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

        return (await query.OrderByDescending(l => l.Id).ToListAsync())
            .DistinctBy(l => l.Id)
            .ToList();
    }

    private static LeadStatsSummaryDto BuildLeadSummary(List<Lead> leads, List<WorkInvoice> invoices)
    {
        var assigned = leads.Count(l => !string.IsNullOrWhiteSpace(l.AssignedTo));
        var won = leads.Count(IsConvertedLead);
        var lost = leads.Count(IsLostLead);
        var eligibleLeads = leads.Where(l => !IsLostLead(l)).ToList();
        var eligibleLeadValue = eligibleLeads.Sum(l => ResolveLeadValue(l, invoices));
        var followUps = leads.SelectMany(l => l.FollowUps ?? Enumerable.Empty<FollowUpEntry>()).ToList();

        return new LeadStatsSummaryDto
        {
            TotalLeads = leads.Count,
            AssignedLeads = assigned,
            UnassignedLeads = leads.Count - assigned,
            WonLeads = won,
            LostLeads = lost,
            OpenLeads = leads.Count - won - lost,
            EligibleLeadCount = eligibleLeads.Count,
            TotalEligibleLeadValue = eligibleLeadValue,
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

    private static async Task<Dictionary<int, decimal>> LoadEmployeePayrollTotalsAsync(
        AppDbContext db,
        List<UserRoleEntry> employees,
        bool isSuperAdmin,
        int? effectiveAdminId,
        int? month,
        int? year)
    {
        var employeeIds = employees
            .Select(e => e.Id)
            .Distinct()
            .ToList();

        if (employeeIds.Count == 0)
            return new Dictionary<int, decimal>();

        var query = db.PayrollRecords.AsNoTracking()
            .Where(r => employeeIds.Contains(r.EmployeeId));

        if (effectiveAdminId.HasValue)
        {
            query = query.Where(r => r.AdminId == effectiveAdminId.Value);
        }
        else if (!isSuperAdmin)
        {
            return new Dictionary<int, decimal>();
        }

        if (month.HasValue && month.Value >= 1 && month.Value <= 12)
        {
            query = query.Where(r => r.PeriodMonth == month.Value);
        }

        if (year.HasValue && year.Value >= 2000)
        {
            query = query.Where(r => r.PeriodYear == year.Value);
        }

        var records = await query
            .Select(r => new { r.Id, r.AdminId, r.EmployeeId, r.PeriodYear, r.PeriodMonth, r.BasicSalary })
            .ToListAsync();

        return records
            .DistinctBy(r => r.Id)
            .DistinctBy(r => (r.AdminId, r.EmployeeId, r.PeriodYear, r.PeriodMonth))
            .GroupBy(r => r.EmployeeId)
            .ToDictionary(g => g.Key, g => g.Sum(r => Math.Max(0m, r.BasicSalary)));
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
        Dictionary<int, decimal> payrollTotalByEmpId,
        int? month,
        int? year)
    {
        var executives = employees
            .Where(e => !string.Equals(e.Role, "Admin", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(e.Role, "Super Admin", StringComparison.OrdinalIgnoreCase) &&
                        (string.Equals(e.Role, "Sales Executive", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(e.EmploymentType, "Freelancer", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(e.EmploymentType, "Permanent", StringComparison.OrdinalIgnoreCase) ||
                         salariesByEmpId.ContainsKey(e.Id)))
            .DistinctBy(e => e.Id)
            .OrderBy(e => e.Name)
            .ToList();

        var results = new List<SalesExecutiveTargetDetailDto>(executives.Count);
        foreach (var exec in executives)
        {
            var execLeads = FilterLeadsForUser(leads, exec);
            var convertedCount = execLeads.Count(IsConvertedLead);
            var lostCount = execLeads.Count(IsLostLead);
            var pendingCount = execLeads.Count - convertedCount - lostCount;

            // Eligible leads: all non-Lost leads generated/assigned to this executive
            var eligibleLeads = execLeads.Where(l => !IsLostLead(l)).ToList();

            salariesByEmpId.TryGetValue(exec.Id, out var salary);
            bool isFreelancer = string.Equals(exec.EmploymentType, "Freelancer", StringComparison.OrdinalIgnoreCase);
            bool isPermanent = string.Equals(exec.EmploymentType, "Permanent", StringComparison.OrdinalIgnoreCase) ||
                               (!isFreelancer && salary != null);

            decimal? monthlyMinTarget = null;
            decimal? monthlyMaxTarget = null;
            decimal? achievedTarget = null;
            decimal? belowPct = null;
            decimal? abovePct = null;
            decimal? expectedValue = null;
            decimal? totalValue = null;
            decimal? remainingValue = null;

            if (isFreelancer)
            {
                var autoAchieved = CalculateAutoAchievedSales(execLeads, invoices, month, year);
                achievedTarget = decimal.Round(
                    (month.HasValue || year.HasValue) ? autoAchieved : (exec.AchievedTargetValue ?? autoAchieved),
                    2,
                    MidpointRounding.AwayFromZero);

                // ExpectedValue = 10% of Requirement Form Budget (never Payroll target)
                var requirementBudget = eligibleLeads.Sum(ResolveRequirementBudget);
                expectedValue = decimal.Round(requirementBudget * 10m / 100m, 2, MidpointRounding.AwayFromZero);

                // TotalValue = already calculated Payroll salary from existing PayrollRecords
                totalValue = decimal.Round(payrollTotalByEmpId.GetValueOrDefault(exec.Id, 0m), 2, MidpointRounding.AwayFromZero);
                remainingValue = decimal.Round(expectedValue.Value - totalValue.Value, 2, MidpointRounding.AwayFromZero);

                monthlyMinTarget = exec.MinimumTargetValue;
                monthlyMaxTarget = exec.SalesTargetValue;
                belowPct = exec.BelowTargetCommissionPercent;
                abovePct = exec.AtOrAboveTargetCommissionPercent;
            }

            PermanentEmployeeSalaryDetailDto? salaryDetail = !isFreelancer && (isPermanent || salary != null)
                ? ToSalaryDto(exec, salary)
                : null;

            var leadDetails = execLeads.Select(l => new SalesExecutiveLeadDetailDto
            {
                Id = l.Id,
                LeadId = l.LeadId,
                LeadName = l.LeadName,
                CompanyName = l.CompanyName,
                MobileNumber = l.MobileNumber,
                Email = l.Email,
                Location = l.Location,
                LeadStatus = l.LeadStatus,
                Priority = l.Priority,
                Source = l.Source,
                AssignedTo = l.AssignedTo,
                CreatedDate = l.CreatedDate,
                AssignedDate = l.AssignedDate,
                FollowUpDate = l.FollowUpDate,
                RequirementBudget = ResolveRequirementBudget(l),
                Requirements = l.Requirements?.DistinctBy(r => r.Id).ToList() ?? new List<RequirementEntry>()
            }).ToList();

            results.Add(new SalesExecutiveTargetDetailDto
            {
                EmployeeId = exec.Id,
                EmployeeName = exec.Name ?? "",
                Email = exec.Email ?? "",
                Status = exec.Status ?? "Active",
                EmploymentType = exec.EmploymentType ?? (isPermanent ? "Permanent" : null),
                IsPermanent = isPermanent,
                TotalAssignedLeads = execLeads.Count,
                ConvertedLeads = convertedCount,
                PendingLeads = pendingCount,
                LostLeads = lostCount,
                EligibleLeadCount = eligibleLeads.Count,
                MonthlyMinimumTarget = monthlyMinTarget,
                MonthlyMaximumTarget = monthlyMaxTarget,
                AchievedTarget = achievedTarget,
                BelowTargetCommissionPercent = belowPct,
                AtOrAboveTargetCommissionPercent = abovePct,
                ExpectedValue = expectedValue,
                TotalValue = totalValue,
                RemainingValue = remainingValue,
                SalaryDetail = salaryDetail,
                Leads = leadDetails
            });
        }

        return results;
    }

    private static List<FreelancerLeadStatDto> BuildFreelancerStatistics(
        List<UserRoleEntry> employees,
        List<Lead> leads,
        Dictionary<int, decimal> payrollTotalByEmpId)
    {
        var freelancers = employees
            .Where(e => string.Equals(e.EmploymentType, "Freelancer", StringComparison.OrdinalIgnoreCase))
            .DistinctBy(e => e.Id)
            .OrderBy(e => e.Name)
            .ToList();

        if (freelancers.Count == 0)
            return new List<FreelancerLeadStatDto>();

        var budgetByFreelancerId = freelancers.ToDictionary(f => f.Id, _ => 0m);

        // Assign each eligible qualified (non-Lost) lead to at most one Freelancer to avoid duplicates.
        foreach (var lead in leads.DistinctBy(l => l.Id))
        {
            if (!IsEligibleQualifiedLead(lead))
                continue;

            var matchedFreelancerId = ResolveAssignedFreelancerId(lead, freelancers);
            if (!matchedFreelancerId.HasValue)
                continue;

            var requirementBudget = ResolveRequirementBudget(lead);
            if (requirementBudget > 0m)
            {
                budgetByFreelancerId[matchedFreelancerId.Value] += requirementBudget;
            }
        }

        var results = new List<FreelancerLeadStatDto>(freelancers.Count);
        foreach (var f in freelancers)
        {
            var totalBudget = budgetByFreelancerId.GetValueOrDefault(f.Id, 0m);
            var expectedValue = decimal.Round(totalBudget * 10m / 100m, 2, MidpointRounding.AwayFromZero);
            var totalValue = decimal.Round(payrollTotalByEmpId.GetValueOrDefault(f.Id, 0m), 2, MidpointRounding.AwayFromZero);
            var remainingValue = decimal.Round(expectedValue - totalValue, 2, MidpointRounding.AwayFromZero);

            results.Add(new FreelancerLeadStatDto
            {
                EmployeeId = f.Id,
                EmployeeName = f.Name ?? "",
                EmploymentType = "Freelancer",
                ExpectedValue = expectedValue,
                TotalValue = totalValue,
                RemainingValue = remainingValue
            });
        }

        return results;
    }

    private static int? ResolveAssignedFreelancerId(Lead lead, List<UserRoleEntry> freelancers)
    {
        var assigned = lead.AssignedTo?.Trim();
        if (string.IsNullOrWhiteSpace(assigned))
            return null;

        var scoped = freelancers
            .Where(f => !lead.AdminId.HasValue || !f.AdminId.HasValue || f.AdminId == lead.AdminId)
            .ToList();

        var byId = scoped.FirstOrDefault(f =>
            string.Equals(f.Id.ToString(CultureInfo.InvariantCulture), assigned, StringComparison.OrdinalIgnoreCase));
        if (byId != null) return byId.Id;

        var byEmail = scoped.FirstOrDefault(f =>
            !string.IsNullOrWhiteSpace(f.Email) &&
            string.Equals(f.Email.Trim(), assigned, StringComparison.OrdinalIgnoreCase));
        if (byEmail != null) return byEmail.Id;

        var byName = scoped.FirstOrDefault(f =>
            !string.IsNullOrWhiteSpace(f.Name) &&
            string.Equals(f.Name.Trim(), assigned, StringComparison.OrdinalIgnoreCase));
        return byName?.Id;
    }

    private static bool IsEligibleQualifiedLead(Lead lead)
    {
        if (IsLostLead(lead))
            return false;

        var status = lead.LeadStatus?.Trim();
        if (string.IsNullOrWhiteSpace(status))
            return false;

        return string.Equals(status, "Qualified", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(status, "Proposal Sent", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(status, "Negotiation", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(status, "Won", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(status, "Converted", StringComparison.OrdinalIgnoreCase);
    }

    private static decimal ResolveRequirementBudget(Lead lead)
    {
        if (lead.Requirements == null || lead.Requirements.Count == 0)
            return 0m;

        return lead.Requirements
            .DistinctBy(r => r.Id)
            .Where(r => !string.Equals(r.Status?.Trim(), "Lost", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(r.Status?.Trim(), "Cancelled", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(r.Status?.Trim(), "Canceled", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(r.Status?.Trim(), "Rejected", StringComparison.OrdinalIgnoreCase))
            .Sum(r => ParseMoney(r.Budget));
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

    private static bool IsLostLead(Lead lead) =>
        string.Equals(lead.LeadStatus?.Trim(), "Lost", StringComparison.OrdinalIgnoreCase);

    private static bool IsConvertedLead(Lead lead)
    {
        var status = lead.LeadStatus?.Trim();
        return string.Equals(status, "Won", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(status, "Converted", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Resolves a single monetary value for a lead from its linked CRM records
    /// (Quotation -> Proposal -> Estimation -> Requirement Budget -> Invoice)
    /// to avoid duplicate summation across quotes for the same lead.
    /// </summary>
    private static decimal ResolveLeadValue(Lead lead, List<WorkInvoice> invoices)
    {
        var quotationValue = lead.Quotations?
            .Where(q => !string.Equals(q.Status?.Trim(), "Rejected", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(q => string.Equals(q.Status?.Trim(), "Approved", StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(q => q.Id)
            .Select(q => ParseMoney(q.GrandTotal))
            .FirstOrDefault(v => v > 0m) ?? 0m;
        if (quotationValue > 0m) return quotationValue;

        var proposalValue = lead.Proposals?
            .Where(p => !string.Equals(p.Status?.Trim(), "Rejected", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(p => string.Equals(p.Status?.Trim(), "Approved", StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(p => p.Id)
            .Select(p =>
            {
                var gt = ParseMoney(p.GrandTotal);
                return gt > 0m ? gt : ParseMoney(p.Budget);
            })
            .FirstOrDefault(v => v > 0m) ?? 0m;
        if (proposalValue > 0m) return proposalValue;

        var estimationValue = lead.Estimations?
            .Where(e => !string.Equals(e.Status?.Trim(), "Rejected", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(e => string.Equals(e.Status?.Trim(), "Approved", StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(e => e.Id)
            .Select(e => ParseMoney(e.Total))
            .FirstOrDefault(v => v > 0m) ?? 0m;
        if (estimationValue > 0m) return estimationValue;

        var requirementValue = lead.Requirements?
            .Sum(r => ParseMoney(r.Budget)) ?? 0m;
        if (requirementValue > 0m) return requirementValue;

        if (invoices.Count > 0)
        {
            var leadCode = lead.LeadId?.Trim();
            var leadName = lead.LeadName?.Trim();
            var invoiceTotal = invoices
                .Where(inv => (!lead.AdminId.HasValue || !inv.AdminId.HasValue || inv.AdminId == lead.AdminId) &&
                              ((!string.IsNullOrEmpty(leadCode) && string.Equals(inv.ClientId?.Trim(), leadCode, StringComparison.OrdinalIgnoreCase)) ||
                               (!string.IsNullOrEmpty(leadName) && string.Equals(inv.ClientName?.Trim(), leadName, StringComparison.OrdinalIgnoreCase))))
                .Sum(inv => inv.GrandTotal > 0m ? inv.GrandTotal : (inv.Amount > 0m ? inv.Amount : inv.EffectivePaidAmount));
            if (invoiceTotal > 0m) return invoiceTotal;
        }

        return 0m;
    }

    private static decimal ParseMoney(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return 0m;
        var cleaned = new string(raw.Where(c => char.IsDigit(c) || c == '.' || c == '-').ToArray());
        if (decimal.TryParse(cleaned, NumberStyles.Number | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value))
        {
            return value > 0m ? value : 0m;
        }
        return 0m;
    }

    private static List<Lead> FilterLeadsForUser(List<Lead> leads, UserRoleEntry user)
    {
        var name = (user.Name ?? "").Trim();
        var email = (user.Email ?? "").Trim();
        var idStr = user.Id.ToString(CultureInfo.InvariantCulture);

        return leads.Where(l =>
            (!l.AdminId.HasValue || !user.AdminId.HasValue || l.AdminId == user.AdminId) &&
            ((!string.IsNullOrEmpty(name) && string.Equals(l.AssignedTo?.Trim(), name, StringComparison.OrdinalIgnoreCase)) ||
             (!string.IsNullOrEmpty(email) && string.Equals(l.AssignedTo?.Trim(), email, StringComparison.OrdinalIgnoreCase)) ||
             string.Equals(l.AssignedTo?.Trim(), idStr, StringComparison.OrdinalIgnoreCase)))
            .DistinctBy(l => l.Id)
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
