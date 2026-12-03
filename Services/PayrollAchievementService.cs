using System.Globalization;
using CrmLeadManagement.Models;
using Microsoft.EntityFrameworkCore;

namespace CrmLeadManagement.Services;

/// <summary>
/// Automatically calculates and synchronizes monthly Payroll Achieved Target
/// from successfully received (and non-cancelled, non-refunded) invoice payments.
/// </summary>
public static class PayrollAchievementService
{
    public static async Task<Dictionary<int, decimal>> CalculateMonthlyAchievedTargetsAsync(
        AppDbContext db,
        int adminId,
        int month,
        int year)
    {
        var orgUsers = await db.Users.AsNoTracking()
            .Where(u => u.AdminId == adminId && u.Status == "Active")
            .OrderBy(u => u.Id)
            .ToListAsync();

        var freelancers = orgUsers
            .Where(u => string.Equals(u.EmploymentType, "Freelancer", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var result = freelancers.ToDictionary(f => f.Id, _ => 0m);
        if (freelancers.Count == 0)
        {
            return result;
        }

        // Map any user identifier (Id, Email, Name) in this organization -> UserId,
        // prioritizing Sales Executives when duplicate names exist.
        var orderedUsers = orgUsers
            .OrderByDescending(u => string.Equals(u.Role, "Sales Executive", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
            .ThenByDescending(u => string.Equals(u.EmploymentType, "Freelancer", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
            .ThenBy(u => u.Id)
            .ToList();

        var userByIdentifier = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var u in orderedUsers)
        {
            userByIdentifier.TryAdd(u.Id.ToString(CultureInfo.InvariantCulture), u.Id);
            if (!string.IsNullOrWhiteSpace(u.Email))
                userByIdentifier.TryAdd(u.Email.Trim(), u.Id);
            if (!string.IsNullOrWhiteSpace(u.Name))
                userByIdentifier.TryAdd(u.Name.Trim(), u.Id);
        }

        var leads = await db.Leads.AsNoTracking()
            .Where(l => l.AdminId == adminId)
            .Select(l => new LeadMatchInfo(
                l.Id,
                l.LeadId ?? "",
                l.LeadName ?? "",
                l.CompanyName ?? "",
                l.AssignedTo ?? ""))
            .ToListAsync();

        var projectsById = await db.WorkProjects.AsNoTracking()
            .IgnoreAutoIncludes()
            .Where(p => p.AdminId == adminId)
            .Select(p => new ProjectMatchInfo(
                p.Id,
                p.AdminId,
                p.ClientName ?? "",
                p.ClientCompany ?? "",
                p.ProjectManager ?? "",
                p.AssignedMembers ?? ""))
            .ToDictionaryAsync(p => p.Id);

        var projectIds = projectsById.Keys.ToList();

        var invoices = await db.WorkInvoices.AsNoTracking()
            .IgnoreAutoIncludes()
            .Where(i => i.AdminId == adminId || projectIds.Contains(i.ProjectId))
            .Select(i => new InvoiceMatchInfo(
                i.Id,
                i.AdminId,
                i.ProjectId,
                i.ClientId ?? "",
                i.ClientName ?? "",
                i.ClientCompany ?? "",
                i.InvoiceDate ?? "",
                i.PaymentDate ?? "",
                i.PaymentStatus ?? "",
                i.GrandTotal,
                i.PaidAmount))
            .ToListAsync();

        var invoiceIds = invoices.Select(i => i.Id).ToList();
        var paymentsByInvoice = invoiceIds.Count == 0
            ? new Dictionary<int, List<PaymentMatchInfo>>()
            : (await db.WorkPayments.AsNoTracking()
                .IgnoreAutoIncludes()
                .Where(p => invoiceIds.Contains(p.InvoiceId))
                .Select(p => new PaymentMatchInfo(
                    p.Id,
                    p.InvoiceId,
                    p.PaymentNumber ?? "",
                    p.Amount,
                    p.PaymentDate ?? "",
                    p.PaymentMethod ?? "",
                    p.TransactionReference ?? "",
                    p.CreatedDate ?? ""))
                .ToListAsync())
                .GroupBy(p => p.InvoiceId)
                .ToDictionary(g => g.Key, g => g.OrderBy(x => x.Id).ToList());

        var rawTotals = freelancers.ToDictionary(f => f.Id, _ => 0m);

        foreach (var inv in invoices)
        {
            // Cancelled invoices must never be counted.
            if (IsCancelledStatus(inv.PaymentStatus))
                continue;

            projectsById.TryGetValue(inv.ProjectId, out var project);
            var executiveId = ResolveExecutiveIdForInvoice(inv, project, leads, userByIdentifier);
            if (!executiveId.HasValue || !rawTotals.ContainsKey(executiveId.Value))
                continue;

            var invIsRefunded = IsRefundedStatus(inv.PaymentStatus);
            var invIsExplicitlyUnpaid = IsExplicitlyUnpaidStatus(inv.PaymentStatus) && inv.PaidAmount <= 0m;
            paymentsByInvoice.TryGetValue(inv.Id, out var invPayments);

            if (invPayments != null && invPayments.Count > 0)
            {
                var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var p in invPayments)
                {
                    if (!IsUniquePayment(p, seenKeys))
                        continue;

                    if (!TryGetTransactionDate(p, inv, out var txDate))
                        continue;

                    if (txDate.Month != month || txDate.Year != year)
                        continue;

                    if (IsRefundPayment(p))
                    {
                        rawTotals[executiveId.Value] -= Math.Abs(p.Amount);
                        continue;
                    }

                    // If whole invoice was marked Refunded without negative refund rows, do not count.
                    if (invIsRefunded || invIsExplicitlyUnpaid)
                        continue;

                    if (p.Amount > 0m)
                    {
                        rawTotals[executiveId.Value] += p.Amount;
                    }
                }
            }
            else if (inv.PaidAmount > 0m &&
                     !invIsRefunded &&
                     !IsExplicitlyUnpaidStatus(inv.PaymentStatus) &&
                     !IsPendingStatus(inv.PaymentStatus))
            {
                var dateStr = !string.IsNullOrWhiteSpace(inv.PaymentDate) ? inv.PaymentDate : inv.InvoiceDate;
                if (TryParseDate(dateStr, out var iDate) && iDate.Month == month && iDate.Year == year)
                {
                    var countedAmount = inv.GrandTotal > 0m
                        ? Math.Min(inv.PaidAmount, inv.GrandTotal)
                        : inv.PaidAmount;
                    rawTotals[executiveId.Value] += countedAmount;
                }
            }
        }

        foreach (var kv in rawTotals)
        {
            result[kv.Key] = Math.Max(0m, decimal.Round(kv.Value, 2, MidpointRounding.AwayFromZero));
        }

        return result;
    }

    public static async Task<List<FreelancerPayrollRow>> BuildFreelancerPayrollRowsAsync(
        AppDbContext db,
        int adminId,
        int month,
        int year,
        List<PayrollRecord> existingRecords)
    {
        var freelancers = await db.Users.AsNoTracking()
            .Where(u => u.AdminId == adminId &&
                        u.Status == "Active" &&
                        u.EmploymentType == "Freelancer")
            .OrderBy(u => u.Name)
            .ToListAsync();

        if (freelancers.Count == 0)
            return new List<FreelancerPayrollRow>();

        var monthlyAchieved = await CalculateMonthlyAchievedTargetsAsync(db, adminId, month, year);
        var recordMap = existingRecords.ToDictionary(r => r.EmployeeId, r => r);
        var rows = new List<FreelancerPayrollRow>(freelancers.Count);

        foreach (var freelancer in freelancers)
        {
            var autoAchieved = monthlyAchieved.GetValueOrDefault(freelancer.Id, 0m);
            var minTarget = freelancer.MinimumTargetValue ?? 0m;
            var maxTarget = freelancer.SalesTargetValue ?? 0m;
            var belowPct = freelancer.BelowTargetCommissionPercent ?? 8m;
            var abovePct = freelancer.AtOrAboveTargetCommissionPercent ?? 10m;
            var appliedRate = autoAchieved >= minTarget ? abovePct : belowPct;
            var calculatedSalary = decimal.Round(autoAchieved * appliedRate / 100m, 2, MidpointRounding.AwayFromZero);

            recordMap.TryGetValue(freelancer.Id, out var existingRecord);
            rows.Add(new FreelancerPayrollRow
            {
                EmployeeId = freelancer.Id,
                EmployeeName = freelancer.Name ?? "",
                EmployeeEmail = freelancer.Email ?? "",
                MinimumTarget = minTarget,
                MaximumTarget = maxTarget,
                BelowTargetPercent = belowPct,
                AboveTargetPercent = abovePct,
                AutoAchievedTarget = autoAchieved,
                AchievedTarget = autoAchieved,
                IsManualOverride = false,
                AppliedRatePercent = appliedRate,
                CalculatedSalary = calculatedSalary,
                IsAlreadyProcessed = existingRecord != null,
                IsPaid = existingRecord != null && string.Equals(existingRecord.Status, "Paid", StringComparison.OrdinalIgnoreCase)
            });
        }

        return rows;
    }

    /// <summary>
    /// Synchronizes AchievedTargetValue on active Freelancer user records (for the current month)
    /// and updates any unpaid PayrollRecords for the specified month(s)/year(s).
    /// Paid historical PayrollRecords are never altered.
    /// </summary>
    public static async Task SyncMonthlyAchievementsAsync(
        AppDbContext db,
        int adminId,
        IEnumerable<(int Month, int Year)>? affectedPeriods = null)
    {
        if (adminId <= 0) return;

        var now = DateTime.Today;
        var periods = (affectedPeriods ?? Array.Empty<(int Month, int Year)>())
            .Where(p => p.Month >= 1 && p.Month <= 12 && p.Year >= 2000)
            .Distinct()
            .ToList();

        if (!periods.Any(p => p.Month == now.Month && p.Year == now.Year))
        {
            periods.Add((now.Month, now.Year));
        }

        var trackedFreelancers = await db.Users
            .Where(u => u.AdminId == adminId &&
                        u.Status == "Active" &&
                        u.EmploymentType == "Freelancer")
            .ToListAsync();

        if (trackedFreelancers.Count == 0) return;

        var changed = false;
        foreach (var (month, year) in periods)
        {
            var achievedByUser = await CalculateMonthlyAchievedTargetsAsync(db, adminId, month, year);
            var isCurrentMonth = month == now.Month && year == now.Year;

            var unpaidRecords = await db.PayrollRecords
                .Where(r => r.AdminId == adminId &&
                            r.PeriodMonth == month &&
                            r.PeriodYear == year &&
                            r.Status != "Paid")
                .ToListAsync();

            var recordMap = unpaidRecords.ToDictionary(r => r.EmployeeId, r => r);

            foreach (var freelancer in trackedFreelancers)
            {
                var achieved = achievedByUser.GetValueOrDefault(freelancer.Id, 0m);

                if (isCurrentMonth && freelancer.AchievedTargetValue != achieved)
                {
                    freelancer.AchievedTargetValue = achieved;
                    changed = true;
                }

                if (recordMap.TryGetValue(freelancer.Id, out var rec))
                {
                    var minTarget = freelancer.MinimumTargetValue ?? 0m;
                    var belowPct = freelancer.BelowTargetCommissionPercent ?? 8m;
                    var abovePct = freelancer.AtOrAboveTargetCommissionPercent ?? 10m;
                    var appliedRate = achieved >= minTarget ? abovePct : belowPct;
                    var calculatedSalary = decimal.Round(achieved * appliedRate / 100m, 2, MidpointRounding.AwayFromZero);

                    var grossPay = decimal.Round(calculatedSalary + rec.Allowances + rec.OvertimePay, 2, MidpointRounding.AwayFromZero);
                    var netPay = decimal.Round(grossPay - rec.Deductions, 2, MidpointRounding.AwayFromZero);

                    if (rec.BasicSalary != calculatedSalary || rec.GrossPay != grossPay || rec.NetPay != netPay)
                    {
                        rec.BasicSalary = calculatedSalary;
                        rec.GrossPay = grossPay;
                        rec.NetPay = netPay;
                        rec.ProcessedAt = DateTime.UtcNow;
                        changed = true;
                    }
                }
            }
        }

        if (changed)
        {
            await db.SaveChangesAsync();
        }
    }

    public static async Task SyncForInvoiceAsync(
        AppDbContext db,
        WorkInvoice? invoice,
        params string?[] extraDateStrings)
    {
        if (invoice == null) return;

        var adminId = invoice.AdminId;
        if (!adminId.HasValue || adminId.Value <= 0)
        {
            if (invoice.ProjectId > 0)
            {
                adminId = await db.WorkProjects.AsNoTracking()
                    .IgnoreAutoIncludes()
                    .Where(p => p.Id == invoice.ProjectId)
                    .Select(p => p.AdminId)
                    .FirstOrDefaultAsync();
            }
        }

        if (!adminId.HasValue || adminId.Value <= 0) return;

        var periods = new List<(int Month, int Year)>();
        var candidateDates = new List<string?> { invoice.PaymentDate, invoice.InvoiceDate };
        candidateDates.AddRange(extraDateStrings);

        if (invoice.Payments != null)
        {
            candidateDates.AddRange(invoice.Payments.Select(p => p.PaymentDate));
        }

        foreach (var ds in candidateDates)
        {
            if (TryParseDate(ds, out var dt))
            {
                periods.Add((dt.Month, dt.Year));
            }
        }

        await SyncMonthlyAchievementsAsync(db, adminId.Value, periods);
    }

    private static int? ResolveExecutiveIdForInvoice(
        InvoiceMatchInfo inv,
        ProjectMatchInfo? project,
        List<LeadMatchInfo> leads,
        Dictionary<string, int> userByIdentifier)
    {
        LeadMatchInfo? matchedLead = null;

        // 1. Direct ClientId -> LeadId / Id match
        if (!string.IsNullOrWhiteSpace(inv.ClientId))
        {
            var cid = inv.ClientId.Trim();
            matchedLead = leads.FirstOrDefault(l =>
                string.Equals(l.LeadId.Trim(), cid, StringComparison.OrdinalIgnoreCase) ||
                l.Id.ToString(CultureInfo.InvariantCulture) == cid);
        }

        // 2. ClientName / ClientCompany -> LeadName / CompanyName match
        if (matchedLead == null)
        {
            var clientNames = new[] { inv.ClientName, project?.ClientName }
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Select(s => s!.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var clientCompanies = new[] { inv.ClientCompany, project?.ClientCompany }
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Select(s => s!.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (clientNames.Count > 0 || clientCompanies.Count > 0)
            {
                matchedLead = leads.FirstOrDefault(l =>
                    !string.IsNullOrWhiteSpace(l.AssignedTo) &&
                    clientNames.Any(n => string.Equals(l.LeadName.Trim(), n, StringComparison.OrdinalIgnoreCase)) &&
                    clientCompanies.Any(c => string.Equals(l.CompanyName.Trim(), c, StringComparison.OrdinalIgnoreCase)));

                matchedLead ??= leads.FirstOrDefault(l =>
                    !string.IsNullOrWhiteSpace(l.AssignedTo) &&
                    clientNames.Any(n => string.Equals(l.LeadName.Trim(), n, StringComparison.OrdinalIgnoreCase) ||
                                         string.Equals(l.CompanyName.Trim(), n, StringComparison.OrdinalIgnoreCase)));

                matchedLead ??= leads.FirstOrDefault(l =>
                    !string.IsNullOrWhiteSpace(l.AssignedTo) &&
                    clientCompanies.Any(c => string.Equals(l.CompanyName.Trim(), c, StringComparison.OrdinalIgnoreCase) ||
                                             string.Equals(l.LeadName.Trim(), c, StringComparison.OrdinalIgnoreCase)));
            }
        }

        if (matchedLead != null && !string.IsNullOrWhiteSpace(matchedLead.AssignedTo))
        {
            if (userByIdentifier.TryGetValue(matchedLead.AssignedTo.Trim(), out var execId))
            {
                return execId;
            }
        }

        // 3. Fallback to Project Manager / AssignedMembers if lead link is missing
        if (project != null)
        {
            if (!string.IsNullOrWhiteSpace(project.ProjectManager) &&
                userByIdentifier.TryGetValue(project.ProjectManager.Trim(), out var pmId))
            {
                return pmId;
            }

            if (!string.IsNullOrWhiteSpace(project.AssignedMembers))
            {
                var members = project.AssignedMembers
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                foreach (var member in members)
                {
                    if (userByIdentifier.TryGetValue(member, out var mId))
                    {
                        return mId;
                    }
                }
            }
        }

        return null;
    }

    private static bool IsUniquePayment(PaymentMatchInfo p, HashSet<string> seenKeys)
    {
        if (p.Id > 0 && !seenKeys.Add($"ID:{p.Id}"))
            return false;

        if (!string.IsNullOrWhiteSpace(p.PaymentNumber))
        {
            var sign = p.Amount < 0 || IsRefundPayment(p) ? "REF" : "PAY";
            if (!seenKeys.Add($"NUM:{sign}:{p.PaymentNumber.Trim()}"))
                return false;
        }

        if (!string.IsNullOrWhiteSpace(p.TransactionReference))
        {
            var sign = p.Amount < 0 || IsRefundPayment(p) ? "REF" : "PAY";
            var datePart = (p.PaymentDate ?? "").Trim();
            if (!seenKeys.Add($"REF:{sign}:{p.TransactionReference.Trim()}:{p.Amount.ToString(CultureInfo.InvariantCulture)}:{datePart}"))
                return false;
        }

        return true;
    }

    private static bool IsCancelledStatus(string? status) =>
        string.Equals(status?.Trim(), "Cancelled", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(status?.Trim(), "Canceled", StringComparison.OrdinalIgnoreCase);

    private static bool IsRefundedStatus(string? status) =>
        string.Equals(status?.Trim(), "Refunded", StringComparison.OrdinalIgnoreCase);

    private static bool IsExplicitlyUnpaidStatus(string? status) =>
        string.Equals(status?.Trim(), "Unpaid", StringComparison.OrdinalIgnoreCase);

    private static bool IsPendingStatus(string? status) =>
        string.Equals(status?.Trim(), "Pending", StringComparison.OrdinalIgnoreCase);

    private static bool IsRefundPayment(PaymentMatchInfo p)
    {
        if (p.Amount < 0m) return true;
        var method = p.PaymentMethod?.Trim() ?? "";
        var number = p.PaymentNumber?.Trim() ?? "";
        return string.Equals(method, "Refund", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(method, "Refunded", StringComparison.OrdinalIgnoreCase) ||
               number.StartsWith("REF-", StringComparison.OrdinalIgnoreCase) ||
               number.StartsWith("RFD-", StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryGetTransactionDate(PaymentMatchInfo p, InvoiceMatchInfo inv, out DateTime dt)
    {
        if (TryParseDate(p.PaymentDate, out dt)) return true;
        if (TryParseDate(p.CreatedDate, out dt)) return true;
        if (TryParseDate(inv.PaymentDate, out dt)) return true;
        if (TryParseDate(inv.InvoiceDate, out dt)) return true;
        dt = default;
        return false;
    }

    private static bool TryParseDate(string? raw, out DateTime dt)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            dt = default;
            return false;
        }

        return DateTime.TryParse(raw.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out dt) ||
               DateTime.TryParse(raw.Trim(), out dt);
    }

    private sealed record LeadMatchInfo(int Id, string LeadId, string LeadName, string CompanyName, string AssignedTo);
    private sealed record ProjectMatchInfo(int Id, int? AdminId, string ClientName, string ClientCompany, string ProjectManager, string AssignedMembers);
    private sealed record InvoiceMatchInfo(int Id, int? AdminId, int ProjectId, string ClientId, string ClientName, string ClientCompany, string InvoiceDate, string PaymentDate, string PaymentStatus, decimal GrandTotal, decimal PaidAmount);
    private sealed record PaymentMatchInfo(int Id, int InvoiceId, string PaymentNumber, decimal Amount, string PaymentDate, string PaymentMethod, string TransactionReference, string CreatedDate);
}
