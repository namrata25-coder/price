using CrmLeadManagement.Models;
using Microsoft.EntityFrameworkCore;

namespace CrmLeadManagement.Services;

/// <summary>
/// Keeps subscriptions up to date even when nobody logs in:
///  • every hour, trials / paid plans whose end date has passed are marked "Expired"
///    (so Super Admin lists and reports show the real status);
///  • when a trial or paid plan ends within the next 3 days, the company admin gets the
///    "TRIAL_EXPIRING" email (Super Admin → Email Templates) – at most once per day.
/// </summary>
public class SubscriptionExpiryBackgroundService : BackgroundService
{
    private static readonly TimeSpan RunInterval = TimeSpan.FromHours(1);
    private static readonly TimeSpan StartupDelay = TimeSpan.FromMinutes(2);
    private const int ReminderDaysBeforeEnd = 3;

    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<SubscriptionExpiryBackgroundService> _logger;

    public SubscriptionExpiryBackgroundService(
        IServiceProvider serviceProvider,
        ILogger<SubscriptionExpiryBackgroundService> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("SubscriptionExpiryBackgroundService started.");

        try
        {
            await Task.Delay(StartupDelay, stoppingToken); // let startup migrations / seeding finish first
        }
        catch (OperationCanceledException)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "Error while updating subscription expiry status / reminders.");
            }

            try
            {
                await Task.Delay(RunInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        _logger.LogInformation("SubscriptionExpiryBackgroundService stopped.");
    }

    private async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        using var scope = _serviceProvider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var emailService = scope.ServiceProvider.GetRequiredService<ISaaSEmailService>();
        var nowUtc = DateTime.UtcNow;

        // 1. Mark ended trials / paid plans as Expired
        var ended = await db.CompanySubscriptions
            .Where(s => s.EndDate <= nowUtc && (s.Status == SubscriptionLifecycle.StatusTrial || s.Status == SubscriptionLifecycle.StatusActive))
            .ToListAsync(cancellationToken);
        foreach (var sub in ended)
        {
            sub.Status = SubscriptionLifecycle.StatusExpired;
        }
        if (ended.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
            _logger.LogInformation("Marked {Count} subscription(s) as Expired.", ended.Count);
        }

        // 2. "Expiring soon" reminders (once per day per company)
        var reminderLimit = nowUtc.AddDays(ReminderDaysBeforeEnd);
        var oneDayAgo = nowUtc.AddHours(-23);
        var endingSoon = await db.CompanySubscriptions
            .Where(s => s.EndDate > nowUtc && s.EndDate <= reminderLimit &&
                        (s.Status == SubscriptionLifecycle.StatusTrial || s.Status == SubscriptionLifecycle.StatusActive) &&
                        (s.LastExpiryReminderAt == null || s.LastExpiryReminderAt < oneDayAgo))
            .ToListAsync(cancellationToken);

        foreach (var sub in endingSoon)
        {
            var admin = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == sub.AdminId, cancellationToken);
            if (admin == null || string.IsNullOrWhiteSpace(admin.Email)) continue;

            int daysLeft = Math.Max(1, (int)Math.Ceiling((sub.EndDate - nowUtc).TotalDays));
            try
            {
                var (sent, message) = await emailService.SendTemplatedEmailAsync(
                    "TRIAL_EXPIRING",
                    admin.Email,
                    admin.Name ?? "Admin",
                    new Dictionary<string, string>
                    {
                        { "CompanyName", admin.CompanyName ?? "Your Company" },
                        { "AdminName", admin.Name ?? "Admin" },
                        { "AdminCode", admin.AdminCode ?? "" },
                        { "PlanName", sub.PlanName },
                        { "DaysLeft", daysLeft.ToString() },
                        { "ExpiryDate", sub.EndDate.ToString("dd MMM yyyy") }
                    });

                if (!sent)
                {
                    _logger.LogWarning("Expiry reminder for AdminId {AdminId} not sent: {Message}", sub.AdminId, message);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Expiry reminder for AdminId {AdminId} failed.", sub.AdminId);
            }

            // Recorded even when SMTP is not configured, so a missing mail server does not cause a retry every hour.
            sub.LastExpiryReminderAt = nowUtc;
        }

        if (endingSoon.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
