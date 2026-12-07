namespace CrmLeadManagement.Models;

/// <summary>
/// An industry category on the Industry Management page (Hospital, Tourism, Salon, ...).
/// Fully database driven: users add, edit and delete categories themselves.
/// AdminId = company that owns it; null = Super Admin's catalog.
/// </summary>
public class IndustryCategory
{
    public int Id { get; set; }
    public int? AdminId { get; set; }
    public string Name { get; set; } = "";
    public string? Icon { get; set; }               // Bootstrap icon name, e.g. "hospital"
    public string? ImagePath { get; set; }          // optional uploaded image/icon
    public string? ShortDescription { get; set; }
    public string? FullDescription { get; set; }
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public List<IndustryProduct> Products { get; set; } = new();
}

/// <summary>
/// A product inside an industry category (e.g. "Hospital Management Mobile App").
/// Every product has its own details, URLs, image and pricing.
/// </summary>
public class IndustryProduct
{
    public int Id { get; set; }
    public int? AdminId { get; set; }
    public int IndustryCategoryId { get; set; }
    public IndustryCategory? IndustryCategory { get; set; }

<<<<<<< HEAD
    /// <summary>Product, Service or CustomSoftware (see IndustryItemKinds).</summary>
    public string Kind { get; set; } = IndustryItemKinds.Product;

    public string Name { get; set; } = "";
    /// <summary>Product Type / Service Type / Software Category, depending on Kind.</summary>
    public string ProductType { get; set; } = "";
=======
    public string Name { get; set; } = "";
    public string ProductType { get; set; } = "";       // Website / Mobile App / Software / any custom type
>>>>>>> 915399b (update)
    public string? ShortDescription { get; set; }
    public string? FullDescription { get; set; }
    public string? Features { get; set; }               // one per line
    public string? Modules { get; set; }                // one per line (software modules)
    public string? Technologies { get; set; }           // comma separated
    public string? Platforms { get; set; }              // comma separated (Android, iOS, Web...)
    public string? DemoUrl { get; set; }
    public string? LiveUrl { get; set; }
    public string? ImagePath { get; set; }
    public decimal? DevelopmentPrice { get; set; }
    public decimal? MonthlyMaintenancePrice { get; set; }
    public decimal? YearlyMaintenancePrice { get; set; }
    public string? PricingType { get; set; }            // Fixed / Starting From / Subscription / Custom Quote / any custom
    public string? PricingDetails { get; set; }
    public string Status { get; set; } = "Active";      // Active / Inactive / Draft
    public string? CustomFieldsJson { get; set; }       // extra label/value fields added by the user
<<<<<<< HEAD

    // Service / Custom Software specific
    public string? DeliveryTime { get; set; }           // Service: delivery time, Custom Software: development timeline
    public int? RevisionsIncluded { get; set; }         // Service
    public string? SupportPeriod { get; set; }          // Service
    public string? Deliverables { get; set; }           // Service: scope of work / deliverables, one per line
    public decimal? HourlyRate { get; set; }            // Service
    public string? DeploymentType { get; set; }         // Custom Software: Cloud / On-Premise / Hybrid
    public string? UserLimit { get; set; }              // Custom Software
    public string? Integrations { get; set; }           // Custom Software, comma separated
    public string? LicenseType { get; set; }            // Custom Software
=======
>>>>>>> 915399b (update)
    public int SortOrder { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Remembers which catalog owner already received the sample data, so it is added only once.</summary>
public class IndustryCatalogSeed
{
    public int Id { get; set; }
    public int OwnerKey { get; set; }                   // AdminId, or 0 for the Super Admin catalog
    public DateTime SeededAt { get; set; } = DateTime.UtcNow;
}

public class IndustryCustomField
{
    public string Label { get; set; } = "";
    public string Value { get; set; } = "";
}

<<<<<<< HEAD
public static class IndustryItemKinds
{
    public const string Product = "Product";
    public const string Service = "Service";
    public const string CustomSoftware = "CustomSoftware";

    public static readonly string[] All = { Product, Service, CustomSoftware };

    public static string Label(string kind) => kind switch
    {
        Service => "Service",
        CustomSoftware => "Custom Software",
        _ => "Product"
    };
}

=======
>>>>>>> 915399b (update)
public static class IndustryCatalogDefaults
{
    public static readonly string[] ProductTypes = { "Website", "Mobile App", "Software", "Custom" };

<<<<<<< HEAD
    public static readonly string[] ServiceTypes =
    {
        "Web Development", "App Development", "UI/UX Design", "SEO & Digital Marketing",
        "Maintenance & Support", "Cloud & Hosting", "Consulting"
    };

    public static readonly string[] ServicePricingTypes =
        { "Fixed", "Hourly", "Monthly Retainer", "Project Based", "Custom Quote" };

    public static readonly string[] SoftwareCategories =
    {
        "ERP", "CRM", "HRMS & Payroll", "Billing & Inventory", "School / College ERP",
        "Hospital Management", "Booking System", "Custom"
    };

    public static readonly string[] DeploymentTypes = { "Cloud", "On-Premise", "Hybrid" };

    public static readonly string[] LicenseTypes =
        { "One-time License", "Subscription", "Per User", "Source Code Ownership" };

=======
>>>>>>> 915399b (update)
    public static readonly string[] PricingTypes =
        { "Fixed", "Starting From", "Subscription", "One-time + AMC", "Custom Quote" };

    public static readonly string[] Statuses = { "Active", "Inactive", "Draft" };

    public static readonly string[] Icons =
    {
        "hospital", "airplane", "scissors", "cup-hot", "mortarboard", "house-door", "car-front",
        "heart-pulse", "bag", "building", "shop", "truck", "bank", "briefcase", "camera-reels",
        "controller", "globe", "grid", "lightning", "people"
    };

    public record SampleProduct(string Name, string Type, string Short, string Features, string Tech,
        string? Platforms, string? Modules, decimal Dev, decimal Monthly, decimal Yearly, string Pricing);

    public record SampleCategory(string Name, string Icon, string Short, SampleProduct[] Products);

    /// <summary>Sample data added once per company the first time the page is opened. Everything is editable.</summary>
    public static readonly SampleCategory[] Samples =
    {
        new("Hospital", "hospital", "Software, apps and websites for hospitals and clinics.", new SampleProduct[]
        {
            new("Hospital Management Mobile App", "Mobile App", "Patient app for appointments, reports and payments.",
                "Doctor appointment booking\nOnline consultation\nLab reports download\nMedicine reminders\nOnline payments\nPush notifications",
                "Flutter, Firebase, .NET Core API", "Android, iOS", null, 150000, 5000, 50000, "Starting From"),
            new("Hospital Management Website", "Website", "Responsive hospital website with doctor profiles and booking.",
                "Doctor profiles\nDepartment pages\nOnline appointment form\nHealth blog\nContact & location map",
                "React, .NET Core, SQL Server", "Website", null, 60000, 2500, 25000, "Fixed"),
            new("Hospital Management Software", "Software", "Complete HMS for OPD, IPD, billing, pharmacy and lab.",
                "Role based access\nBilling & insurance\nReports & analytics\nSMS / email alerts",
                ".NET Core, Angular, SQL Server", "Windows, Cloud",
                "OPD Management\nIPD & Ward Management\nPharmacy\nLaboratory\nBilling\nHR & Payroll", 350000, 10000, 100000, "Starting From")
        }),
        new("Tourism", "airplane", "Booking and management solutions for travel businesses.", new SampleProduct[]
        {
            new("Travel Booking Website", "Website", "Tour packages, enquiries and online booking.", "Tour packages\nOnline booking\nPayment gateway\nEnquiry form", "Next.js, Node.js, MongoDB", "Website", null, 70000, 3000, 30000, "Starting From"),
            new("Travel Booking Mobile App", "Mobile App", "Book tours and track trips on mobile.", "Package search\nBooking & payment\nTrip itinerary\nPush notifications", "React Native, Node.js", "Android, iOS", null, 160000, 6000, 60000, "Starting From"),
            new("Tour Management Software", "Software", "Manage tours, guides, vendors and accounts.", "Tour scheduling\nVendor management\nInvoices\nReports", ".NET Core, React, SQL Server", "Cloud", "Tours\nVendors\nAccounts\nCRM", 250000, 8000, 80000, "Custom Quote"),
            new("Hotel Booking System", "Software", "Room inventory, booking engine and front desk.", "Room inventory\nBooking engine\nCheck-in / check-out\nChannel manager", "PHP / Laravel, MySQL", "Cloud", "Front Desk\nHousekeeping\nBilling", 200000, 7000, 70000, "Starting From")
        }),
        new("Salon", "scissors", "Booking and management tools for salons and spas.", new SampleProduct[]
        {
            new("Salon Booking Website", "Website", "Service menu, stylists and online booking.", "Service menu\nOnline booking\nGallery\nOffers", "React, Node.js", "Website", null, 40000, 2000, 20000, "Fixed"),
            new("Salon Booking App", "Mobile App", "Customers book slots and pay from their phone.", "Slot booking\nStylist selection\nOnline payment\nLoyalty points", "Flutter, Firebase", "Android, iOS", null, 120000, 4000, 40000, "Starting From"),
            new("Salon Management Software", "Software", "Billing, staff, inventory and customer records.", "POS billing\nStaff commission\nInventory\nCustomer history", ".NET Core, SQL Server", "Windows, Cloud", "Billing\nStaff\nInventory\nReports", 90000, 3000, 30000, "One-time + AMC"),
            new("Appointment Management System", "Software", "Calendar and reminders for appointments.", "Calendar view\nSMS / WhatsApp reminders\nNo-show tracking", "Node.js, React", "Cloud", null, 50000, 2000, 20000, "Subscription")
        }),
        new("Restaurant", "cup-hot", "Ordering, POS and reservation solutions for restaurants.", new SampleProduct[]
        {
            new("Restaurant Website", "Website", "Menu, gallery and table enquiries.", "Digital menu\nGallery\nReservation form\nGoogle Maps", "Next.js", "Website", null, 35000, 1500, 15000, "Fixed"),
            new("Food Ordering App", "Mobile App", "Online food ordering with delivery tracking.", "Menu & cart\nOnline payment\nOrder tracking\nCoupons", "Flutter, Node.js", "Android, iOS", null, 180000, 7000, 70000, "Starting From"),
            new("Restaurant POS Software", "Software", "Fast billing, KOT and inventory.", "Fast billing\nKOT printing\nInventory\nDaily reports", ".NET Core, SQL Server", "Windows", "Billing\nKitchen (KOT)\nInventory\nReports", 80000, 3000, 30000, "One-time + AMC"),
            new("Table Reservation System", "Software", "Online table booking with live availability.", "Live table status\nOnline booking\nWaitlist\nSMS confirmation", "React, Node.js", "Cloud", null, 60000, 2500, 25000, "Subscription")
        }),
        new("Education", "mortarboard", "Software and apps for schools, colleges and coaching.", new SampleProduct[]
        {
            new("School Management Software", "Software", "Admissions, fees, attendance and exams.", "Admissions\nFee collection\nAttendance\nReport cards", ".NET Core, Angular, SQL Server", "Cloud", "Admissions\nFees\nAttendance\nExams\nTransport", 200000, 8000, 80000, "Starting From"),
            new("Student Mobile App", "Mobile App", "Homework, attendance and notices for students and parents.", "Homework\nAttendance\nNotices\nFee payment", "Flutter", "Android, iOS", null, 120000, 4000, 40000, "Starting From"),
            new("Online Learning Website", "Website", "Courses, video lessons and certificates.", "Course catalog\nVideo lessons\nQuizzes\nCertificates", "Next.js, Node.js", "Website", null, 90000, 4000, 40000, "Starting From"),
            new("Learning Management System", "Software", "Full LMS with batches, tests and analytics.", "Batches\nLive classes\nTests\nAnalytics", "PHP / Laravel, MySQL", "Cloud", "Courses\nBatches\nAssessments\nReports", 250000, 9000, 90000, "Custom Quote")
        }),
        new("Real Estate", "house-door", "Property listing and CRM solutions.", Array.Empty<SampleProduct>()),
        new("Automobile", "car-front", "Showroom, service centre and dealer solutions.", Array.Empty<SampleProduct>()),
        new("Gym & Fitness", "heart-pulse", "Membership, trainer and workout apps.", Array.Empty<SampleProduct>()),
        new("Retail", "bag", "POS, e-commerce and inventory for shops.", Array.Empty<SampleProduct>()),
        new("Other", "grid", "Products that do not fit another industry.", Array.Empty<SampleProduct>())
    };
}
