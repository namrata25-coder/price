using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace CrmLeadManagement.Models;


//<summary>
// EF Core database context for PostgreSQL.
//</summary>
public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        base.OnConfiguring(optionsBuilder);
        optionsBuilder.ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning));
    }

    public DbSet<Lead> Leads => Set<Lead>();
    public DbSet<LeadImage> LeadImages => Set<LeadImage>();
    public DbSet<UserRoleEntry> Users => Set<UserRoleEntry>();
    public DbSet<LeadStatusOption> StatusOptions => Set<LeadStatusOption>();
    public DbSet<LeadSourceOption> SourceOptions => Set<LeadSourceOption>();
    public DbSet<FollowUpSettings> FollowUpSettings => Set<FollowUpSettings>();
    public DbSet<TaxMaster> TaxMasters => Set<TaxMaster>();
    public DbSet<RoleMaster> RoleMasters => Set<RoleMaster>();
    public DbSet<AccessToken> AccessTokens => Set<AccessToken>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductPlan> ProductPlans => Set<ProductPlan>();
    public DbSet<ProductPlanPricing> ProductPlanPricings => Set<ProductPlanPricing>();
    public DbSet<ProductCategoryOption> ProductCategoryOptions => Set<ProductCategoryOption>();
    public DbSet<CompanySubCategoryOption> CompanySubCategoryOptions => Set<CompanySubCategoryOption>();
    public DbSet<ProductPlanOption> ProductPlanOptions => Set<ProductPlanOption>();
    public DbSet<ProductLicenseValidityOption> ProductLicenseValidityOptions => Set<ProductLicenseValidityOption>();
    public DbSet<ProductServiceTypeOption> ProductServiceTypeOptions => Set<ProductServiceTypeOption>();
    public DbSet<PortfolioService> PortfolioServices => Set<PortfolioService>();
    public DbSet<IndustryDemoLink> IndustryDemoLinks => Set<IndustryDemoLink>();
    public DbSet<ServiceOption> ServiceOptions => Set<ServiceOption>();
    public DbSet<IndustryCategory> IndustryCategories => Set<IndustryCategory>();
    public DbSet<IndustryProduct> IndustryProducts => Set<IndustryProduct>();
    public DbSet<IndustryCatalogSeed> IndustryCatalogSeeds => Set<IndustryCatalogSeed>();
    public DbSet<EmployeeSalary> EmployeeSalaries => Set<EmployeeSalary>();
    public DbSet<PayrollRecord> PayrollRecords => Set<PayrollRecord>();
    public DbSet<PayrollExpense> PayrollExpenses => Set<PayrollExpense>();
    public DbSet<OvertimeRequest> OvertimeRequests => Set<OvertimeRequest>();
    public DbSet<HRLeaveRequest> HRLeaveRequests => Set<HRLeaveRequest>();
    public DbSet<HRAttendanceRecord> HRAttendanceRecords => Set<HRAttendanceRecord>();
    public DbSet<HRShiftRosterEntry> HRShiftRosterEntries => Set<HRShiftRosterEntry>();

    public DbSet<EstimationEntry> Estimations => Set<EstimationEntry>();
    public DbSet<QuotationEntry> Quotations => Set<QuotationEntry>();
    public DbSet<ProposalEntry> Proposals => Set<ProposalEntry>();
    public DbSet<FinanceLineItem> FinanceLineItems => Set<FinanceLineItem>();

    // Work Management
    public DbSet<WorkProject>          WorkProjects          => Set<WorkProject>();
    public DbSet<WorkMilestone>        WorkMilestones        => Set<WorkMilestone>();
    public DbSet<WorkTask>             WorkTasks             => Set<WorkTask>();
    public DbSet<WorkInvoice>          WorkInvoices          => Set<WorkInvoice>();
    public DbSet<WorkPayment>          WorkPayments          => Set<WorkPayment>();
    public DbSet<WorkRecurringInvoice> WorkRecurringInvoices => Set<WorkRecurringInvoice>();
    public DbSet<WorkFile>             WorkFiles             => Set<WorkFile>();
    public DbSet<WorkTimesheet>        WorkTimesheets        => Set<WorkTimesheet>();
    public DbSet<WorkExpense>          WorkExpenses          => Set<WorkExpense>();
    public DbSet<WorkNote>             WorkNotes             => Set<WorkNote>();

    // SuperAdmin SaaS Management
    public DbSet<SaaSSubscriptionPlan> SubscriptionPlans     => Set<SaaSSubscriptionPlan>();
    public DbSet<CompanySubscription>  CompanySubscriptions  => Set<CompanySubscription>();
    public DbSet<CmsLandingPageConfig> LandingPageConfigs    => Set<CmsLandingPageConfig>();
    public DbSet<CmsFaqArticle>        FaqArticles           => Set<CmsFaqArticle>();
    public DbSet<SaaSEmailTemplate>    EmailTemplates        => Set<SaaSEmailTemplate>();
    public DbSet<SaaSPlatformSettings> PlatformSettings      => Set<SaaSPlatformSettings>();
    public DbSet<BankTransferRequest>  BankTransferRequests  => Set<BankTransferRequest>();
    public DbSet<SubscriptionPaymentRecord> SubscriptionPayments => Set<SubscriptionPaymentRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var lead = modelBuilder.Entity<Lead>();
        lead.HasKey(l => l.Id);
        lead.HasIndex(l => l.LeadId).IsUnique();
        lead.Property(l => l.Address).HasMaxLength(500);
        lead.Property(l => l.City).HasMaxLength(200);
        lead.Property(l => l.State).HasMaxLength(200);
        lead.Property(l => l.Country).HasMaxLength(200);
        lead.Property(l => l.PurchaseTaxRate).HasPrecision(18, 2);
        lead.Property(l => l.PurchaseTax).HasPrecision(18, 2);
        lead.Property(l => l.PurchaseTotalPrice).HasPrecision(18, 2);
        lead.HasIndex(l => l.ProductId);
        lead.HasIndex(l => l.ServiceId);

        lead.OwnsMany(l => l.CallHistory,       b => b.WithOwner().HasForeignKey("LeadId_FK"));
        lead.OwnsMany(l => l.FollowUps,         b => b.WithOwner().HasForeignKey("LeadId_FK"));
        lead.OwnsMany(l => l.Requirements,      b => b.WithOwner().HasForeignKey("LeadId_FK"));
        lead.OwnsMany(l => l.Visits,            b => b.WithOwner().HasForeignKey("LeadId_FK"));
        lead.OwnsMany(l => l.AssignmentHistory, b => b.WithOwner().HasForeignKey("LeadId_FK"));

        lead.HasMany(l => l.Estimations).WithOne().HasForeignKey("LeadId_FK").OnDelete(DeleteBehavior.Cascade);
        lead.Navigation(l => l.Estimations).AutoInclude();

        lead.HasMany(l => l.Quotations).WithOne().HasForeignKey("LeadId_FK").OnDelete(DeleteBehavior.Cascade);
        lead.Navigation(l => l.Quotations).AutoInclude();

        lead.HasMany(l => l.Proposals).WithOne().HasForeignKey("LeadId_FK").OnDelete(DeleteBehavior.Cascade);
        lead.Navigation(l => l.Proposals).AutoInclude();

        lead.HasMany(l => l.Images).WithOne().HasForeignKey(i => i.LeadId).OnDelete(DeleteBehavior.Cascade);
        lead.Navigation(l => l.Images).AutoInclude();

        modelBuilder.Entity<LeadImage>(img =>
        {
            img.ToTable("LeadImages");
            img.HasKey(i => i.Id);
            img.Property(i => i.ImagePath).HasMaxLength(2048);
            img.Property(i => i.FileName).HasMaxLength(260);
            img.Property(i => i.Caption).HasMaxLength(500);
            img.Property(i => i.UploadedBy).HasMaxLength(200);
            img.Property(i => i.UploadedAt).HasMaxLength(100);
            img.HasIndex(i => i.LeadId);
        });

        modelBuilder.Entity<EstimationEntry>(est =>
        {
            est.ToTable("Estimations");
            est.HasKey(e => e.Id);
            est.HasMany(e => e.Items)
               .WithOne(i => i.Estimation)
               .HasForeignKey(i => i.EstimationId_FK)
               .HasPrincipalKey(e => e.Id)
               .OnDelete(DeleteBehavior.Restrict);
            est.Navigation(e => e.Items).AutoInclude();
        });

        modelBuilder.Entity<QuotationEntry>(quo =>
        {
            quo.ToTable("Quotations");
            quo.HasKey(q => q.Id);
            quo.HasMany(q => q.Items)
               .WithOne(i => i.Quotation)
               .HasForeignKey(i => i.QuotationId_FK)
               .HasPrincipalKey(q => q.Id)
               .OnDelete(DeleteBehavior.Restrict);
            quo.Navigation(q => q.Items).AutoInclude();
        });

        modelBuilder.Entity<ProposalEntry>(pro =>
        {
            pro.ToTable("Proposals");
            pro.HasKey(p => p.Id);
        });

        modelBuilder.Entity<FinanceLineItem>(item =>
        {
            item.ToTable("FinanceLineItems");
            item.HasKey(i => i.Id);
        });

        modelBuilder.Entity<UserRoleEntry>().HasKey(u => u.Id);
        modelBuilder.Entity<UserRoleEntry>().HasIndex(u => u.Email).IsUnique();
        modelBuilder.Entity<UserRoleEntry>().Property(u => u.SalesTargetValue).HasPrecision(18, 2);
        modelBuilder.Entity<UserRoleEntry>().Property(u => u.MinimumTargetValue).HasPrecision(18, 2);
        modelBuilder.Entity<UserRoleEntry>().Property(u => u.AchievedTargetValue).HasPrecision(18, 2);
        modelBuilder.Entity<UserRoleEntry>().Property(u => u.BelowTargetCommissionPercent).HasPrecision(5, 2);
        modelBuilder.Entity<UserRoleEntry>().Property(u => u.AtOrAboveTargetCommissionPercent).HasPrecision(5, 2);
        modelBuilder.Entity<AuditLog>().HasKey(a => a.Id);

        modelBuilder.Entity<Product>(product =>
        {
            product.ToTable("Products");
            product.HasKey(p => p.Id);
            product.Property(p => p.Price).HasPrecision(18, 2);
            product.Property(p => p.TaxRate).HasPrecision(18, 2);
            product.Property(p => p.Name).IsRequired().HasMaxLength(200);
            product.Property(p => p.Category).HasMaxLength(200);
            product.Property(p => p.PlanType).HasMaxLength(500);
            product.Property(p => p.PlanDetailsJson).HasMaxLength(4000);
            product.Property(p => p.LicenseValidity).HasMaxLength(100);
            product.Property(p => p.ServiceType).HasMaxLength(100);
            product.Property(p => p.ProductCode).HasMaxLength(100);
            product.Property(p => p.TaxName).HasMaxLength(100);
            product.Property(p => p.TaxType).HasMaxLength(20);
            product.Property(p => p.PdfPath).HasMaxLength(500);
            product.Property(p => p.ShareToken).HasMaxLength(64);
            product.Property(p => p.Description).IsRequired().HasMaxLength(4000);
            product.Property(p => p.Features).IsRequired().HasMaxLength(4000);
            product.Property(p => p.Url).HasMaxLength(2048);
            product.HasIndex(p => p.AdminId);
            product.HasIndex(p => p.ProductCode);
        });

        modelBuilder.Entity<ProductPlan>(plan =>
        {
            plan.ToTable("ProductPlans");
            plan.HasKey(p => p.Id);
            plan.Property(p => p.PlanName).IsRequired().HasMaxLength(150);
            plan.Property(p => p.Description).IsRequired().HasMaxLength(2000);
            plan.HasOne(p => p.Product)
                .WithMany(pr => pr.Plans)
                .HasForeignKey(p => p.ProductId)
                .OnDelete(DeleteBehavior.Cascade);
            plan.HasIndex(p => p.ProductId);
        });

        modelBuilder.Entity<ProductPlanPricing>(pricing =>
        {
            pricing.ToTable("ProductPlanPricings");
            pricing.HasKey(pr => pr.Id);
            pricing.Property(pr => pr.Duration).IsRequired().HasMaxLength(100);
            pricing.Property(pr => pr.Price).HasPrecision(18, 2);
            pricing.HasOne(pr => pr.ProductPlan)
                .WithMany(p => p.Pricings)
                .HasForeignKey(pr => pr.ProductPlanId)
                .OnDelete(DeleteBehavior.Cascade);
            pricing.HasIndex(pr => pr.ProductPlanId);
        });

        modelBuilder.Entity<ProductCategoryOption>(cat =>
        {
            cat.ToTable("ProductCategoryOptions");
            cat.HasKey(c => c.Id);
            cat.Property(c => c.Name).IsRequired().HasMaxLength(200);
            cat.HasIndex(c => c.AdminId);
        });

        modelBuilder.Entity<CompanySubCategoryOption>(sub =>
        {
            sub.ToTable("CompanySubCategoryOptions");
            sub.HasKey(s => s.Id);
            sub.Property(s => s.CategoryName).IsRequired().HasMaxLength(200);
            sub.Property(s => s.Name).IsRequired().HasMaxLength(200);
            sub.HasIndex(s => new { s.AdminId, s.CategoryName });
        });

        modelBuilder.Entity<ProductPlanOption>(plan =>
        {
            plan.ToTable("ProductPlanOptions");
            plan.HasKey(p => p.Id);
            plan.Property(p => p.Name).IsRequired().HasMaxLength(100);
            plan.HasIndex(p => p.AdminId);
        });

        modelBuilder.Entity<ProductLicenseValidityOption>(val =>
        {
            val.ToTable("ProductLicenseValidityOptions");
            val.HasKey(v => v.Id);
            val.Property(v => v.Name).IsRequired().HasMaxLength(100);
            val.HasIndex(v => v.AdminId);
        });

        modelBuilder.Entity<ProductServiceTypeOption>(st =>
        {
            st.ToTable("ProductServiceTypeOptions");
            st.HasKey(s => s.Id);
            st.Property(s => s.Name).IsRequired().HasMaxLength(100);
            st.HasIndex(s => s.AdminId);
        });

        modelBuilder.Entity<PortfolioService>(service =>
        {
            service.ToTable("PortfolioServices");
            service.HasKey(s => s.Id);
            service.Property(s => s.ProjectName).IsRequired().HasMaxLength(200);
            service.Property(s => s.Category).IsRequired().HasMaxLength(200);
            service.Property(s => s.Type).IsRequired().HasMaxLength(20);
            service.Property(s => s.Description).IsRequired().HasMaxLength(4000);
            service.Property(s => s.Features).IsRequired().HasMaxLength(4000);
            service.Property(s => s.Price).HasPrecision(18, 2);
            service.Property(s => s.DemoLink).HasMaxLength(2048);
            service.Property(s => s.TechStack).HasMaxLength(1000);
            service.Property(s => s.Platforms).HasMaxLength(500);
            service.Property(s => s.PricingRange).HasMaxLength(100);
            service.Property(s => s.DeliveryTime).HasMaxLength(100);
            service.HasIndex(s => s.AdminId);
        });

        modelBuilder.Entity<IndustryCategory>(category =>
        {
            category.ToTable("IndustryCategories");
            category.HasKey(c => c.Id);
            category.Property(c => c.Name).IsRequired().HasMaxLength(100);
            category.Property(c => c.Icon).HasMaxLength(50);
            category.Property(c => c.ImagePath).HasMaxLength(500);
            category.Property(c => c.ShortDescription).HasMaxLength(500);
            category.Property(c => c.FullDescription).HasMaxLength(4000);
            category.HasIndex(c => c.AdminId);
            category.HasMany(c => c.Products)
                .WithOne(p => p.IndustryCategory)
                .HasForeignKey(p => p.IndustryCategoryId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<IndustryProduct>(product =>
        {
            product.ToTable("IndustryProducts");
            product.HasKey(p => p.Id);
            product.Property(p => p.Name).IsRequired().HasMaxLength(200);
            product.Property(p => p.ProductType).IsRequired().HasMaxLength(50);
            product.Property(p => p.ShortDescription).HasMaxLength(500);
            product.Property(p => p.FullDescription).HasMaxLength(8000);
            product.Property(p => p.Features).HasMaxLength(4000);
            product.Property(p => p.Modules).HasMaxLength(4000);
            product.Property(p => p.Technologies).HasMaxLength(1000);
            product.Property(p => p.Platforms).HasMaxLength(500);
            product.Property(p => p.DemoUrl).HasMaxLength(2048);
            product.Property(p => p.LiveUrl).HasMaxLength(2048);
            product.Property(p => p.ImagePath).HasMaxLength(500);
            product.Property(p => p.DevelopmentPrice).HasPrecision(18, 2);
            product.Property(p => p.MonthlyMaintenancePrice).HasPrecision(18, 2);
            product.Property(p => p.YearlyMaintenancePrice).HasPrecision(18, 2);
            product.Property(p => p.PricingType).HasMaxLength(50);
            product.Property(p => p.PricingDetails).HasMaxLength(2000);
            product.Property(p => p.Status).IsRequired().HasMaxLength(20);
            product.Property(p => p.CustomFieldsJson).HasMaxLength(8000);
            product.Property(p => p.Kind).IsRequired().HasMaxLength(20);
            product.Property(p => p.DeliveryTime).HasMaxLength(100);
            product.Property(p => p.SupportPeriod).HasMaxLength(100);
            product.Property(p => p.Deliverables).HasMaxLength(4000);
            product.Property(p => p.HourlyRate).HasPrecision(18, 2);
            product.Property(p => p.DeploymentType).HasMaxLength(100);
            product.Property(p => p.ProjectType).HasMaxLength(100);
            product.Property(p => p.UserLimit).HasMaxLength(100);
            product.Property(p => p.Integrations).HasMaxLength(1000);
            product.Property(p => p.LicenseType).HasMaxLength(50);
            product.HasIndex(p => p.IndustryCategoryId);
            product.HasIndex(p => p.AdminId);
        });

        modelBuilder.Entity<IndustryCatalogSeed>(seed =>
        {
            seed.ToTable("IndustryCatalogSeeds");
            seed.HasKey(s => s.Id);
            seed.HasIndex(s => s.OwnerKey).IsUnique();
        });

        modelBuilder.Entity<ServiceOption>(option =>
        {
            option.ToTable("ServiceOptions");
            option.HasKey(o => o.Id);
            option.Property(o => o.Category).IsRequired().HasMaxLength(30);
            option.Property(o => o.Value).IsRequired().HasMaxLength(100);
            option.HasIndex(o => new { o.AdminId, o.Category });
        });

        modelBuilder.Entity<IndustryDemoLink>(industryDemo =>
        {
            industryDemo.ToTable("IndustryDemoLinks");
            industryDemo.HasKey(link => link.Id);
            industryDemo.Property(link => link.Category).IsRequired().HasMaxLength(200);
            industryDemo.Property(link => link.DemoLink).IsRequired().HasMaxLength(2048);
            industryDemo.HasIndex(link => link.AdminId);
            industryDemo.HasIndex(link => new { link.AdminId, link.Category });
        });

        modelBuilder.Entity<EmployeeSalary>(salary =>
        {
            salary.ToTable("EmployeeSalaries");
            salary.HasKey(s => s.Id);
            salary.Property(s => s.EmployeeName).IsRequired().HasMaxLength(200);
            salary.Property(s => s.BasicSalary).HasPrecision(18, 2);
            salary.Property(s => s.Allowances).HasPrecision(18, 2);
            salary.Property(s => s.Deductions).HasPrecision(18, 2);
            salary.Property(s => s.PaymentMethod).IsRequired().HasMaxLength(40);
            salary.Property(s => s.Notes).HasMaxLength(1000);
            salary.HasIndex(s => new { s.AdminId, s.EmployeeId }).IsUnique();
            salary.HasIndex(s => s.AdminId);
        });

        modelBuilder.Entity<PayrollRecord>(record =>
        {
            record.ToTable("PayrollRecords");
            record.HasKey(r => r.Id);
            record.Property(r => r.EmployeeName).IsRequired().HasMaxLength(200);
            record.Property(r => r.BasicSalary).HasPrecision(18, 2);
            record.Property(r => r.Allowances).HasPrecision(18, 2);
            record.Property(r => r.OvertimePay).HasPrecision(18, 2);
            record.Property(r => r.Deductions).HasPrecision(18, 2);
            record.Property(r => r.GrossPay).HasPrecision(18, 2);
            record.Property(r => r.NetPay).HasPrecision(18, 2);
            record.Property(r => r.Status).IsRequired().HasMaxLength(20);
            record.Property(r => r.Notes).HasMaxLength(1000);
            record.HasIndex(r => new { r.AdminId, r.EmployeeId, r.PeriodYear, r.PeriodMonth }).IsUnique();
            record.HasIndex(r => r.AdminId);
        });

        modelBuilder.Entity<PayrollExpense>(expense =>
        {
            expense.ToTable("PayrollExpenses");
            expense.HasKey(e => e.Id);
            expense.Property(e => e.Category).IsRequired().HasMaxLength(80);
            expense.Property(e => e.Description).IsRequired().HasMaxLength(250);
            expense.Property(e => e.Amount).HasPrecision(18, 2);
            expense.Property(e => e.EmployeeName).HasMaxLength(200);
            expense.Property(e => e.PaymentMethod).IsRequired().HasMaxLength(40);
            expense.Property(e => e.Status).IsRequired().HasMaxLength(20);
            expense.Property(e => e.Notes).HasMaxLength(1000);
            expense.HasIndex(e => new { e.AdminId, e.ExpenseDate });
        });

        modelBuilder.Entity<OvertimeRequest>(overtime =>
        {
            overtime.ToTable("OvertimeRequests");
            overtime.HasKey(o => o.Id);
            overtime.Property(o => o.EmployeeName).IsRequired().HasMaxLength(200);
            overtime.Property(o => o.Hours).HasPrecision(8, 2);
            overtime.Property(o => o.HourlyRate).HasPrecision(18, 2);
            overtime.Property(o => o.TotalAmount).HasPrecision(18, 2);
            overtime.Property(o => o.Reason).IsRequired().HasMaxLength(500);
            overtime.Property(o => o.Status).IsRequired().HasMaxLength(20);
            overtime.HasOne(o => o.PayrollRecord)
                .WithMany()
                .HasForeignKey(o => o.PayrollRecordId)
                .OnDelete(DeleteBehavior.NoAction);
            overtime.HasIndex(o => new { o.AdminId, o.WorkDate });
            overtime.HasIndex(o => o.PayrollRecordId);
        });

        modelBuilder.Entity<HRLeaveRequest>(leave =>
        {
            leave.ToTable("HRLeaveRequests");
            leave.HasKey(r => r.Id);
            leave.Property(r => r.EmployeeName).IsRequired().HasMaxLength(200);
            leave.Property(r => r.LeaveType).IsRequired().HasMaxLength(40);
            leave.Property(r => r.Reason).IsRequired().HasMaxLength(500);
            leave.Property(r => r.Status).IsRequired().HasMaxLength(20);
            leave.HasIndex(r => new { r.AdminId, r.StartDate });
        });

        modelBuilder.Entity<HRAttendanceRecord>(attendance =>
        {
            attendance.ToTable("HRAttendanceRecords");
            attendance.HasKey(r => r.Id);
            attendance.Property(r => r.EmployeeName).IsRequired().HasMaxLength(200);
            attendance.Property(r => r.Status).IsRequired().HasMaxLength(20);
            attendance.Property(r => r.Notes).HasMaxLength(500);
            attendance.HasIndex(r => new { r.AdminId, r.EmployeeId, r.WorkDate }).IsUnique();
        });

        modelBuilder.Entity<HRShiftRosterEntry>(shift =>
        {
            shift.ToTable("HRShiftRosterEntries");
            shift.HasKey(r => r.Id);
            shift.Property(r => r.EmployeeName).IsRequired().HasMaxLength(200);
            shift.Property(r => r.ShiftName).IsRequired().HasMaxLength(80);
            shift.Property(r => r.Notes).HasMaxLength(500);
            shift.HasIndex(r => new { r.AdminId, r.EmployeeId, r.ShiftDate }).IsUnique();
        });

        modelBuilder.Entity<LeadStatusOption>().HasKey(s => s.Id);
        modelBuilder.Entity<LeadStatusOption>().HasIndex(s => s.Value).IsUnique();

        modelBuilder.Entity<LeadSourceOption>().HasKey(s => s.Id);
        modelBuilder.Entity<LeadSourceOption>().HasIndex(s => s.Value).IsUnique();

        modelBuilder.Entity<FollowUpSettings>().HasKey(f => f.Id);
        modelBuilder.Entity<FollowUpSettings>().Property(f => f.Id).ValueGeneratedNever();

        modelBuilder.Entity<TaxMaster>(t =>
        {
            t.ToTable("TaxMasters");
            t.HasKey(x => x.Id);
            t.Property(x => x.TaxRate).HasPrecision(18, 2);
        });

        modelBuilder.Entity<RoleMaster>(r =>
        {
            r.ToTable("RoleMasters");
            r.HasKey(x => x.Id);
            r.HasIndex(x => x.RoleName).IsUnique();
        });

        modelBuilder.Entity<AccessToken>(token =>
        {
            token.ToTable("AccessTokens");
            token.HasKey(t => t.Id);
            token.HasIndex(t => t.TokenHash).IsUnique();
            token.Property(t => t.TokenHash).IsRequired().HasMaxLength(64);
            token.HasOne(t => t.User)
                 .WithMany()
                 .HasForeignKey(t => t.UserId)
                 .OnDelete(DeleteBehavior.Cascade);
        });

        // â”€â”€ Work Management â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

        // Project -> Milestones  (Cascade delete)
        modelBuilder.Entity<WorkProject>()
            .HasMany(p => p.Milestones)
            .WithOne(m => m.Project)
            .HasForeignKey(m => m.ProjectId)
            .OnDelete(DeleteBehavior.Cascade);

        // Project -> Tasks  (Cascade delete)
        modelBuilder.Entity<WorkProject>()
            .HasMany(p => p.Tasks)
            .WithOne(t => t.Project)
            .HasForeignKey(t => t.ProjectId)
            .OnDelete(DeleteBehavior.Cascade);

        // Milestone -> Tasks  â€” NoAction prevents multiple-cascade-paths SQL Server error
        modelBuilder.Entity<WorkMilestone>()
            .HasMany(m => m.Tasks)
            .WithOne(t => t.Milestone)
            .HasForeignKey(t => t.MilestoneId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.NoAction);

        // Project -> Invoices  (Cascade delete)
        modelBuilder.Entity<WorkProject>()
            .HasMany(p => p.Invoices)
            .WithOne(i => i.Project)
            .HasForeignKey(i => i.ProjectId)
            .OnDelete(DeleteBehavior.Cascade);

        // Invoice -> Milestone (NoAction)
        modelBuilder.Entity<WorkInvoice>()
            .HasOne(i => i.Milestone)
            .WithMany()
            .HasForeignKey(i => i.MilestoneId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.NoAction);

        modelBuilder.Entity<WorkInvoice>()
            .HasIndex(i => i.MilestoneId)
            .IsUnique()
            .HasFilter("\"MilestoneId\" IS NOT NULL");

        // Invoice -> Payments (Cascade delete)
        modelBuilder.Entity<WorkInvoice>()
            .HasMany(i => i.Payments)
            .WithOne(p => p.Invoice)
            .HasForeignKey(p => p.InvoiceId)
            .OnDelete(DeleteBehavior.Cascade);

        // Project -> Recurring Invoices (Cascade delete)
        modelBuilder.Entity<WorkRecurringInvoice>()
            .HasOne(r => r.Project)
            .WithMany()
            .HasForeignKey(r => r.ProjectId)
            .OnDelete(DeleteBehavior.Cascade);

        // Recurring Invoice -> Milestone (NoAction)
        modelBuilder.Entity<WorkRecurringInvoice>()
            .HasOne(r => r.Milestone)
            .WithMany()
            .HasForeignKey(r => r.MilestoneId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.NoAction);

        // Project -> Files  (Cascade delete)
        modelBuilder.Entity<WorkProject>()
            .HasMany(p => p.Files)
            .WithOne(f => f.Project)
            .HasForeignKey(f => f.ProjectId)
            .OnDelete(DeleteBehavior.Cascade);

        // Project -> Timesheets  (Cascade delete)
        modelBuilder.Entity<WorkProject>()
            .HasMany(p => p.Timesheets)
            .WithOne(t => t.Project)
            .HasForeignKey(t => t.ProjectId)
            .OnDelete(DeleteBehavior.Cascade);

        // Task -> Timesheets (NoAction to prevent cascade cycle)
        modelBuilder.Entity<WorkTimesheet>()
            .HasOne(t => t.Task)
            .WithMany()
            .HasForeignKey(t => t.TaskId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.NoAction);

        // Project -> Expenses  (Cascade delete)
        modelBuilder.Entity<WorkProject>()
            .HasMany(p => p.Expenses)
            .WithOne(e => e.Project)
            .HasForeignKey(e => e.ProjectId)
            .OnDelete(DeleteBehavior.Cascade);

        // Project -> WorkNotes  (Cascade delete)
        modelBuilder.Entity<WorkProject>()
            .HasMany(p => p.WorkNotes)
            .WithOne(n => n.Project)
            .HasForeignKey(n => n.ProjectId)
            .OnDelete(DeleteBehavior.Cascade);

        // Decimal precisions
        modelBuilder.Entity<WorkProject>().Property(p => p.Budget).HasPrecision(18, 2);
        modelBuilder.Entity<WorkMilestone>().Property(m => m.Amount).HasPrecision(18, 2);
        modelBuilder.Entity<WorkMilestone>().Property(m => m.CompletedAmount).HasPrecision(18, 2);
        modelBuilder.Entity<WorkTask>().Property(t => t.TaskAmount).HasPrecision(18, 2);
        modelBuilder.Entity<WorkTask>().Property(t => t.CompletedAmount).HasPrecision(18, 2);
        modelBuilder.Entity<WorkInvoice>().Property(i => i.Amount).HasPrecision(18, 2);
        modelBuilder.Entity<WorkInvoice>().Property(i => i.TaxRate).HasPrecision(18, 2);
        modelBuilder.Entity<WorkInvoice>().Property(i => i.Tax).HasPrecision(18, 2);
        modelBuilder.Entity<WorkInvoice>().Property(i => i.Discount).HasPrecision(18, 2);
        modelBuilder.Entity<WorkInvoice>().Property(i => i.GrandTotal).HasPrecision(18, 2);
        modelBuilder.Entity<WorkInvoice>().Property(i => i.PaidAmount).HasPrecision(18, 2);
        modelBuilder.Entity<WorkPayment>().Property(p => p.Amount).HasPrecision(18, 2);
        modelBuilder.Entity<WorkRecurringInvoice>().Property(r => r.Amount).HasPrecision(18, 2);
        modelBuilder.Entity<WorkRecurringInvoice>().Property(r => r.TaxRate).HasPrecision(18, 2);
        modelBuilder.Entity<WorkRecurringInvoice>().Property(r => r.Tax).HasPrecision(18, 2);
        modelBuilder.Entity<WorkRecurringInvoice>().Property(r => r.Discount).HasPrecision(18, 2);
        modelBuilder.Entity<WorkRecurringInvoice>().Property(r => r.GrandTotal).HasPrecision(18, 2);
        modelBuilder.Entity<WorkTimesheet>().Property(t => t.HoursWorked).HasPrecision(18, 2);
        modelBuilder.Entity<WorkTimesheet>().Property(t => t.HourlyRate).HasPrecision(18, 2);
        modelBuilder.Entity<WorkTimesheet>().Property(t => t.TotalCost).HasPrecision(18, 2);
        modelBuilder.Entity<WorkExpense>().Property(e => e.Amount).HasPrecision(18, 2);
        modelBuilder.Entity<WorkExpense>().Property(e => e.TaxAmount).HasPrecision(18, 2);
        modelBuilder.Entity<WorkExpense>().Property(e => e.TotalAmount).HasPrecision(18, 2);

        // Auto-include child collections
        modelBuilder.Entity<WorkProject>().Navigation(p => p.Milestones).AutoInclude();
        modelBuilder.Entity<WorkProject>().Navigation(p => p.Tasks).AutoInclude();
        modelBuilder.Entity<WorkProject>().Navigation(p => p.Invoices).AutoInclude();
        modelBuilder.Entity<WorkProject>().Navigation(p => p.Files).AutoInclude();
        modelBuilder.Entity<WorkProject>().Navigation(p => p.Timesheets).AutoInclude();
        modelBuilder.Entity<WorkProject>().Navigation(p => p.Expenses).AutoInclude();
        modelBuilder.Entity<WorkProject>().Navigation(p => p.WorkNotes).AutoInclude();
        modelBuilder.Entity<WorkMilestone>().Navigation(m => m.Tasks).AutoInclude();
        modelBuilder.Entity<WorkInvoice>().Navigation(i => i.Payments).AutoInclude();

        // Enforce UTC DateTime for all PostgreSQL timestamptz columns
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            foreach (var property in entityType.GetProperties())
            {
                if (property.ClrType == typeof(DateTime))
                {
                    property.SetValueConverter(new Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTime, DateTime>(
                        v => v.Kind == DateTimeKind.Utc ? v : DateTime.SpecifyKind(v, DateTimeKind.Utc),
                        v => DateTime.SpecifyKind(v, DateTimeKind.Utc)));
                }
                else if (property.ClrType == typeof(DateTime?))
                {
                    property.SetValueConverter(new Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTime?, DateTime?>(
                        v => v.HasValue ? (v.Value.Kind == DateTimeKind.Utc ? v.Value : DateTime.SpecifyKind(v.Value, DateTimeKind.Utc)) : v,
                        v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v));
                }
            }
        }
    }
}

/// <summary>One selectable Lead Status value (Settings > Lead Status).</summary>
public class LeadStatusOption
{
    public int Id { get; set; }
    public int? AdminId { get; set; }
    public string Value { get; set; } = "";
}

/// <summary>One selectable Lead Source value (Settings > Lead Sources).</summary>
public class LeadSourceOption
{
    public int Id { get; set; }
    public int? AdminId { get; set; }
    public string Value { get; set; } = "";
}
