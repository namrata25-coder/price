using CrmLeadManagement.Models;
using CrmLeadManagement.Models.Dtos;
using CrmLeadManagement.Filters;
using CrmLeadManagement.Security;
using CrmLeadManagement.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

// Keep local development restricted to localhost; production uses PORT for reverse-proxy access.
// Port priority: PORT env var (Render) > --urls / ASPNETCORE_URLS > default http://localhost:5000.
// So locally you can run on another port when 5000 is busy:  dotnet run --urls "http://localhost:5050"
var port = Environment.GetEnvironmentVariable("PORT");
var configuredUrls = builder.Configuration["urls"] ?? Environment.GetEnvironmentVariable("ASPNETCORE_URLS");
if (!string.IsNullOrWhiteSpace(configuredUrls))
{
    builder.WebHost.UseUrls(configuredUrls.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
}
else if (!string.IsNullOrWhiteSpace(port))
{
    builder.WebHost.UseUrls(builder.Environment.IsDevelopment()
        ? $"http://localhost:{port}"
        : $"http://0.0.0.0:{port}");
}
else if (builder.Environment.IsDevelopment())
{
    builder.WebHost.UseUrls("http://localhost:5000");
}

// Forwarded headers for reverse proxies (Render terminates HTTPS in front of the container)
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

// Database connection resolution:
// Strategy & Priority:
// 1. Prefer 'ConnectionStrings:DefaultConnection' (from appsettings, secrets, or 'ConnectionStrings__DefaultConnection' env var)
// 2. Otherwise, read 'DATABASE_URL' (from Render, Docker, Heroku, or environment)
// 3. In non-production environments: fallback to local PostgreSQL (127.0.0.1:5432)

string? connectionString = null;
string connectionSource = "Not configured";

// 1. Check ConnectionStrings:DefaultConnection (supports appsettings, env vars via ConnectionStrings__DefaultConnection)
var configConn = builder.Configuration.GetConnectionString("DefaultConnection")
              ?? Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
              ?? Environment.GetEnvironmentVariable("ConnectionStrings:DefaultConnection");

bool isSqlServer = !string.IsNullOrWhiteSpace(configConn) && (
    configConn.Contains("trusted_connection", StringComparison.OrdinalIgnoreCase) ||
    configConn.Contains("pricingdb", StringComparison.OrdinalIgnoreCase) ||
    configConn.Contains("MSSQLLocalDB", StringComparison.OrdinalIgnoreCase) ||
    configConn.Contains("Initial Catalog", StringComparison.OrdinalIgnoreCase) ||
    configConn.Contains("Data Source", StringComparison.OrdinalIgnoreCase) ||
    configConn.Contains("Integrated Security", StringComparison.OrdinalIgnoreCase)
);

if (isSqlServer)
{
    connectionString = configConn;
    connectionSource = "Microsoft SQL Server ('pricingdb')";
}
else if (!string.IsNullOrWhiteSpace(configConn))
{
    try
    {
        var parsed = ConnectionStringHelper.FromUrl(configConn);
        if (!string.IsNullOrWhiteSpace(parsed))
        {
            connectionString = parsed;
            connectionSource = "Configuration 'ConnectionStrings:DefaultConnection'";
            if (builder.Environment.IsDevelopment())
            {
                var before = connectionString;
                connectionString = ConnectionStringHelper.PreferIpv4(connectionString);
                if (!string.Equals(before, connectionString, StringComparison.Ordinal))
                    connectionSource += " (IPv4)";
            }
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[WARNING] Could not parse connection string '{configConn}': {ex.Message}. Falling back to default.");
        connectionString = null;
    }
}
else
{
    // 2. Otherwise, check DATABASE_URL
    var databaseUrl = builder.Configuration["DATABASE_URL"]
                   ?? Environment.GetEnvironmentVariable("DATABASE_URL");

    if (!string.IsNullOrWhiteSpace(databaseUrl))
    {
        connectionString = ConnectionStringHelper.FromUrl(databaseUrl);
        connectionSource = "Environment variable 'DATABASE_URL'";
        if (builder.Environment.IsDevelopment())
        {
            var before = connectionString;
            connectionString = ConnectionStringHelper.PreferIpv4(connectionString);
            if (!string.Equals(before, connectionString, StringComparison.Ordinal))
                connectionSource += " (IPv4)";
        }
    }
}

// 3. Fallback or validate
if (string.IsNullOrWhiteSpace(connectionString))
{
    if (builder.Environment.IsProduction())
    {
        // Safe startup validation: Never log secrets, report checked keys and clear instructions
        throw new InvalidOperationException(
            "CRITICAL: Database connection string is not configured for Production.\n" +
            "Checked the following configuration sources (all were missing or empty):\n" +
            "  1. Configuration 'ConnectionStrings:DefaultConnection' (or env var 'ConnectionStrings__DefaultConnection')\n" +
            "  2. Environment variable 'DATABASE_URL'\n\n" +
            "To resolve this in the Render dashboard:\n" +
            "  1. Open your Render dashboard and navigate to your Web Service.\n" +
            "  2. Go to the 'Environment' tab.\n" +
            "  3. Set 'DATABASE_URL' to your PostgreSQL connection string (Internal Database URL if database is on Render),\n" +
            "     or set 'ConnectionStrings__DefaultConnection' with your Npgsql connection string.\n" +
            "  4. Click 'Save changes' to trigger a redeploy.");
    }

    // Development fallback
    connectionString = "Host=127.0.0.1;Port=5432;Database=crm;Username=postgres;Password=postgres;SSL Mode=Prefer;";
    connectionSource = "Local development fallback (127.0.0.1:5432)";
}

// Check for Render internal hostname used outside Render's private network
if (builder.Environment.IsDevelopment() && !isSqlServer)
{
    try
    {
        var csb = new Npgsql.NpgsqlConnectionStringBuilder(connectionString);
        if (ConnectionStringHelper.IsRenderInternalHost(csb.Host))
        {
            Console.WriteLine(
                $"[WARNING] Detected Render internal hostname '{csb.Host}' while running in Development. " +
                "Render internal hostnames are only reachable from within Render's private network. " +
                "For local development connecting to Render PostgreSQL, use the External Database URL instead.");
        }
    }
    catch { /* Ignore parsing check in development */ }
}

builder.Services.AddDbContext<AppDbContext>(options =>
{
    if (isSqlServer)
    {
        options.UseSqlServer(connectionString, sql =>
        {
            sql.EnableRetryOnFailure(5, TimeSpan.FromSeconds(8), null);
            sql.CommandTimeout(60);
            sql.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery);
        });
    }
    else
    {
        options.UseNpgsql(connectionString, npgsql =>
        {
            npgsql.EnableRetryOnFailure(5, TimeSpan.FromSeconds(8), null);
            npgsql.CommandTimeout(60);
            npgsql.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery);
        });
    }
    options.ConfigureWarnings(w =>
    {
        w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.PendingModelChangesWarning);
        w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.MultipleCollectionIncludeWarning);
    });
});

// Lets the static LeadStore/SettingsStore classes reach the current request's
// AppDbContext without changing every controller's constructor â€” see DbAccessor.cs.
builder.Services.AddHttpContextAccessor();

// Authentication: Cookie scheme for browser sessions + Bearer scheme for API/mobile
builder.Services.AddScoped<ITokenService, TokenService>();
builder.Services.AddScoped<IAuditLogService, AuditLogService>();
builder.Services.AddHttpClient();
builder.Services.AddScoped<ISaaSEmailService, SaaSEmailService>();
builder.Services.AddScoped<ISaaSPaymentService, SaaSPaymentService>();
builder.Services.AddScoped<ISubscriptionLimitService, SubscriptionLimitService>();
builder.Services.AddSingleton<LocalFileStorage>();
builder.Services.AddScoped<IFileStorage>(sp =>
{
    var config = sp.GetRequiredService<IConfiguration>();
    var provider = (config["FileStorage:Provider"] ?? "Local").Trim();
    if (string.Equals(provider, "Cloudinary", StringComparison.OrdinalIgnoreCase))
    {
        var http = sp.GetRequiredService<IHttpClientFactory>().CreateClient();
        var cloudinary = new CloudinaryFileStorage(http, config);
        if (cloudinary.IsConfigured)
            return cloudinary;

        sp.GetRequiredService<ILoggerFactory>()
            .CreateLogger("FileStorage")
            .LogWarning("FileStorage:Provider is 'Cloudinary' but credentials are missing; falling back to Local storage.");
    }
    return sp.GetRequiredService<LocalFileStorage>();
});
builder.Services.AddAuthentication(options =>
    {
        options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        options.DefaultSignInScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        options.DefaultAuthenticateScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = CookieAuthenticationDefaults.AuthenticationScheme;
    })
    .AddCookie(CookieAuthenticationDefaults.AuthenticationScheme, options =>
    {
        options.LoginPath = "/login";
        options.LogoutPath = "/logout";
        options.AccessDeniedPath = "/login";
        options.ExpireTimeSpan = TimeSpan.FromHours(12);
        options.SlidingExpiration = true;
        options.Cookie.Name = "VisionCRM.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Events.OnRedirectToLogin = context =>
        {
            if (context.Request.Path.StartsWithSegments("/api"))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.ContentType = "application/json";
                return context.Response.WriteAsync("{\"Message\":\"Unauthorized\"}");
            }
            context.Response.Redirect(context.RedirectUri);
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            if (context.Request.Path.StartsWithSegments("/api"))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Response.ContentType = "application/json";
                return context.Response.WriteAsync("{\"Message\":\"Forbidden\"}");
            }
            context.Response.Redirect(context.RedirectUri);
            return Task.CompletedTask;
        };
    })
    .AddScheme<AuthenticationSchemeOptions, BearerTokenAuthenticationHandler>(BearerTokenAuthenticationHandler.SchemeName, null);

// Cleanup expired/revoked access tokens older than 7 days daily
builder.Services.AddHostedService<TokenCleanupBackgroundService>();
// Marks ended plans as Expired and sends "plan expiring soon" reminder emails (hourly)
builder.Services.AddHostedService<CrmLeadManagement.Services.SubscriptionExpiryBackgroundService>();

// Rate limiting for auth endpoints (10 requests/minute per IP)
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, token) =>
    {
        context.HttpContext.Response.ContentType = "application/json";
        var error = new ApiError { Message = "Too many requests. Please try again later." };
        await context.HttpContext.Response.WriteAsync(System.Text.Json.JsonSerializer.Serialize(error), cancellationToken: token);
    };
    options.AddPolicy("AuthRateLimit", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 0
            }));
});

builder.Services.AddControllersWithViews(options =>
    {
        // Saves tracked changes before the response starts (see Filters/SaveChangesFilter.cs).
        options.Filters.Add<SaveChangesFilter>();
    })
    .AddJsonOptions(options =>
    {
        // Keep API responses readable (PascalCase already matches the model properties,
        // this just avoids surprises if a client sends camelCase â€” it's accepted either way).
        options.JsonSerializerOptions.PropertyNamingPolicy = null;
        options.JsonSerializerOptions.ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles;
    });

// CORS: named policy reading Cors:AllowedOrigins in Production; allow any origin in Development
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();
builder.Services.AddCors(options =>
{
    options.AddPolicy("CorsPolicy", policy =>
    {
        if (builder.Environment.IsDevelopment())
        {
            policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod();
        }
        else if (allowedOrigins.Length > 0)
        {
            policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod().AllowCredentials();
        }
    });
});

// Swagger / OpenAPI with Bearer authentication
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo
    {
        Title = "CRM Lead Management API",
        Version = "v1",
        Description = "JSON REST API for the Leads, Settings, and Auth modules with Bearer token authentication."
    });

    // Add Bearer Http security definition (user enters only the token)
    options.AddSecurityDefinition("Bearer", new Microsoft.OpenApi.Models.OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = Microsoft.OpenApi.Models.SecuritySchemeType.Http,
        Scheme = "bearer",
        In = Microsoft.OpenApi.Models.ParameterLocation.Header,
        Description = "Enter your opaque bearer token (without the 'Bearer ' prefix)."
    });

    options.AddSecurityRequirement(new Microsoft.OpenApi.Models.OpenApiSecurityRequirement
    {
        {
            new Microsoft.OpenApi.Models.OpenApiSecurityScheme
            {
                Reference = new Microsoft.OpenApi.Models.OpenApiReference
                {
                    Type = Microsoft.OpenApi.Models.ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });

    // FullName of a nested type contains '+', which Swagger UI cannot resolve in $ref pointers.
    options.CustomSchemaIds(type => type.FullName?.Replace("+", "."));
    options.ResolveConflictingActions(apiDescriptions => apiDescriptions.First());
    options.OperationFilter<CrmLeadManagement.Services.AppServiceRequestMediaTypesOperationFilter>();

    var xmlFile = $"{System.Reflection.Assembly.GetExecutingAssembly().GetName().Name}.xml";
    var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
    if (File.Exists(xmlPath))
    {
        options.IncludeXmlComments(xmlPath);
    }
});

var app = builder.Build();

// Forwarded headers MUST run first in the pipeline for correct reverse proxy IP/scheme detection
app.UseForwardedHeaders();

// Wire up DbAccessor so LeadStore/SettingsStore can find the current request's DbContext.
DbAccessor.Initialize(app.Services.GetRequiredService<IHttpContextAccessor>());

// Resolve uploads storage path (Storage:UploadsPath or default to wwwroot/uploads)
var uploadsPath = builder.Configuration["Storage:UploadsPath"];
if (string.IsNullOrWhiteSpace(uploadsPath))
{
    var webRoot = app.Environment.WebRootPath;
    if (string.IsNullOrWhiteSpace(webRoot))
    {
        webRoot = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
    }
    uploadsPath = Path.Combine(webRoot, "uploads");
}

if (!Directory.Exists(uploadsPath))
{
    Directory.CreateDirectory(uploadsPath);
}

// Set uploads path on attachment services
FinanceAttachmentService.UploadsPath = uploadsPath;
WorkAttachmentService.UploadsPath = uploadsPath;

// Applies pending EF Core migrations on startup, then seeds initial data if tables are empty.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var startupLogger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("DatabaseStartup");

    try
    {
        var dbConn = db.Database.GetDbConnection();
        startupLogger.LogInformation("Connecting to database '{Database}' on server '{DataSource}' (resolved via {ConnectionSource})...",
            dbConn.Database, dbConn.DataSource, connectionSource);
        startupLogger.LogInformation("Database configuration: {SafeDescription}",
            ConnectionStringHelper.GetSafeConnectionDescription(connectionString));

        if (db.Database.IsSqlServer())
        {
            startupLogger.LogInformation("Using Microsoft SQL Server. Ensuring database and tables exist in 'pricingdb'...");
            db.Database.EnsureCreated();
            db.Database.ExecuteSqlRaw(@"
                IF OBJECT_ID(N'dbo.FollowUpEntry', N'U') IS NOT NULL
                BEGIN
                    IF COL_LENGTH(N'dbo.FollowUpEntry', N'NextFollowUpDate') IS NULL
                        ALTER TABLE [dbo].[FollowUpEntry] ADD [NextFollowUpDate] NVARCHAR(MAX) NULL;
                END
                IF OBJECT_ID(N'dbo.RequirementEntry', N'U') IS NOT NULL
                BEGIN
                    IF COL_LENGTH(N'dbo.RequirementEntry', N'AttachmentPath') IS NULL
                        ALTER TABLE [dbo].[RequirementEntry] ADD [AttachmentPath] NVARCHAR(MAX) NULL;
                    IF COL_LENGTH(N'dbo.RequirementEntry', N'AttachmentFileName') IS NULL
                        ALTER TABLE [dbo].[RequirementEntry] ADD [AttachmentFileName] NVARCHAR(MAX) NULL;
                END
            ");
            db.Database.ExecuteSqlRaw(@"
                IF OBJECT_ID(N'dbo.SubscriptionPlans', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.SubscriptionPlans', N'AllowedModules') IS NULL ALTER TABLE [dbo].[SubscriptionPlans] ADD [AllowedModules] NVARCHAR(MAX) NULL;
                IF OBJECT_ID(N'dbo.CompanySubscriptions', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.CompanySubscriptions', N'LastExpiryReminderAt') IS NULL ALTER TABLE [dbo].[CompanySubscriptions] ADD [LastExpiryReminderAt] DATETIME2 NULL;
                IF COL_LENGTH(N'dbo.Leads', N'CompanyCategory') IS NULL ALTER TABLE [dbo].[Leads] ADD [CompanyCategory] NVARCHAR(200) NULL;
                IF COL_LENGTH(N'dbo.Leads', N'CompanySubCategory') IS NULL ALTER TABLE [dbo].[Leads] ADD [CompanySubCategory] NVARCHAR(200) NULL;
                IF COL_LENGTH(N'dbo.Leads', N'Address') IS NULL ALTER TABLE [dbo].[Leads] ADD [Address] NVARCHAR(500) NULL;
                IF COL_LENGTH(N'dbo.Leads', N'City') IS NULL ALTER TABLE [dbo].[Leads] ADD [City] NVARCHAR(200) NULL;
                IF COL_LENGTH(N'dbo.Leads', N'State') IS NULL ALTER TABLE [dbo].[Leads] ADD [State] NVARCHAR(200) NULL;
                IF COL_LENGTH(N'dbo.Leads', N'Country') IS NULL ALTER TABLE [dbo].[Leads] ADD [Country] NVARCHAR(200) NULL;
                IF COL_LENGTH(N'dbo.Leads', N'ProductId') IS NULL ALTER TABLE [dbo].[Leads] ADD [ProductId] INT NULL;
                IF COL_LENGTH(N'dbo.Leads', N'ProductDetailsJson') IS NULL ALTER TABLE [dbo].[Leads] ADD [ProductDetailsJson] NVARCHAR(MAX) NULL;
                IF COL_LENGTH(N'dbo.Leads', N'ServiceId') IS NULL ALTER TABLE [dbo].[Leads] ADD [ServiceId] INT NULL;
                IF COL_LENGTH(N'dbo.Leads', N'ServiceDetailsJson') IS NULL ALTER TABLE [dbo].[Leads] ADD [ServiceDetailsJson] NVARCHAR(MAX) NULL;
                IF COL_LENGTH(N'dbo.Leads', N'PurchaseType') IS NULL ALTER TABLE [dbo].[Leads] ADD [PurchaseType] NVARCHAR(MAX) NULL;
                IF COL_LENGTH(N'dbo.Leads', N'PurchaseItemId') IS NULL ALTER TABLE [dbo].[Leads] ADD [PurchaseItemId] INT NULL;
                IF COL_LENGTH(N'dbo.Leads', N'PurchaseItemName') IS NULL ALTER TABLE [dbo].[Leads] ADD [PurchaseItemName] NVARCHAR(MAX) NULL;
                IF COL_LENGTH(N'dbo.Leads', N'PurchaseDescription') IS NULL ALTER TABLE [dbo].[Leads] ADD [PurchaseDescription] NVARCHAR(MAX) NULL;
                IF COL_LENGTH(N'dbo.Leads', N'PurchaseFeatures') IS NULL ALTER TABLE [dbo].[Leads] ADD [PurchaseFeatures] NVARCHAR(MAX) NULL;
                IF COL_LENGTH(N'dbo.Leads', N'PurchasePrice') IS NULL ALTER TABLE [dbo].[Leads] ADD [PurchasePrice] DECIMAL(18,2) NULL;
                IF COL_LENGTH(N'dbo.Leads', N'PurchaseTaxRate') IS NULL ALTER TABLE [dbo].[Leads] ADD [PurchaseTaxRate] DECIMAL(18,2) NULL;
                IF COL_LENGTH(N'dbo.Leads', N'PurchaseTax') IS NULL ALTER TABLE [dbo].[Leads] ADD [PurchaseTax] DECIMAL(18,2) NULL;
                IF COL_LENGTH(N'dbo.Leads', N'PurchaseTotalPrice') IS NULL ALTER TABLE [dbo].[Leads] ADD [PurchaseTotalPrice] DECIMAL(18,2) NULL;
                IF COL_LENGTH(N'dbo.Leads', N'PurchaseTaxName') IS NULL ALTER TABLE [dbo].[Leads] ADD [PurchaseTaxName] NVARCHAR(MAX) NULL;
                IF COL_LENGTH(N'dbo.Leads', N'PurchaseCategory') IS NULL ALTER TABLE [dbo].[Leads] ADD [PurchaseCategory] NVARCHAR(MAX) NULL;
                IF COL_LENGTH(N'dbo.Leads', N'PurchaseProjectType') IS NULL ALTER TABLE [dbo].[Leads] ADD [PurchaseProjectType] NVARCHAR(MAX) NULL;
                IF COL_LENGTH(N'dbo.Leads', N'PurchasePlatform') IS NULL ALTER TABLE [dbo].[Leads] ADD [PurchasePlatform] NVARCHAR(MAX) NULL;
                IF COL_LENGTH(N'dbo.Leads', N'PurchaseTechnologyStack') IS NULL ALTER TABLE [dbo].[Leads] ADD [PurchaseTechnologyStack] NVARCHAR(MAX) NULL;
                IF COL_LENGTH(N'dbo.Leads', N'PurchaseQuantity') IS NULL ALTER TABLE [dbo].[Leads] ADD [PurchaseQuantity] INT NULL;
                IF COL_LENGTH(N'dbo.Leads', N'PurchaseDuration') IS NULL ALTER TABLE [dbo].[Leads] ADD [PurchaseDuration] NVARCHAR(MAX) NULL;
                IF COL_LENGTH(N'dbo.Leads', N'PurchaseStartDate') IS NULL ALTER TABLE [dbo].[Leads] ADD [PurchaseStartDate] NVARCHAR(MAX) NULL;
                IF COL_LENGTH(N'dbo.Leads', N'PurchaseEndDate') IS NULL ALTER TABLE [dbo].[Leads] ADD [PurchaseEndDate] NVARCHAR(MAX) NULL;
                IF COL_LENGTH(N'dbo.Leads', N'PurchaseProductDate') IS NULL ALTER TABLE [dbo].[Leads] ADD [PurchaseProductDate] NVARCHAR(MAX) NULL;
                IF COL_LENGTH(N'dbo.Leads', N'PurchaseExpectedDeliveryDate') IS NULL ALTER TABLE [dbo].[Leads] ADD [PurchaseExpectedDeliveryDate] NVARCHAR(MAX) NULL;
                IF COL_LENGTH(N'dbo.Leads', N'PurchaseProductAdditionalRequirements') IS NULL ALTER TABLE [dbo].[Leads] ADD [PurchaseProductAdditionalRequirements] NVARCHAR(MAX) NULL;
                IF COL_LENGTH(N'dbo.Leads', N'PurchaseAdditionalRequirements') IS NULL ALTER TABLE [dbo].[Leads] ADD [PurchaseAdditionalRequirements] NVARCHAR(MAX) NULL;
                IF COL_LENGTH(N'dbo.Leads', N'CustomRequirements') IS NULL ALTER TABLE [dbo].[Leads] ADD [CustomRequirements] NVARCHAR(MAX) NULL;
                IF NOT EXISTS (
                    SELECT 1 FROM sys.indexes
                    WHERE name = N'IX_Leads_ProductId' AND object_id = OBJECT_ID(N'dbo.Leads')
                )
                    CREATE INDEX [IX_Leads_ProductId] ON [dbo].[Leads] ([ProductId]);
                IF NOT EXISTS (
                    SELECT 1 FROM sys.indexes
                    WHERE name = N'IX_Leads_ServiceId' AND object_id = OBJECT_ID(N'dbo.Leads')
                )
                    CREATE INDEX [IX_Leads_ServiceId] ON [dbo].[Leads] ([ServiceId]);
                IF OBJECT_ID(N'dbo.LeadImages', N'U') IS NULL
                BEGIN
                    CREATE TABLE [dbo].[LeadImages] (
                        [Id] INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        [LeadId] INT NOT NULL,
                        [AdminId] INT NULL,
                        [ImagePath] NVARCHAR(2048) NOT NULL,
                        [FileName] NVARCHAR(260) NOT NULL,
                        [Caption] NVARCHAR(500) NULL,
                        [UploadedBy] NVARCHAR(200) NOT NULL,
                        [UploadedAt] NVARCHAR(100) NOT NULL,
                        CONSTRAINT [FK_LeadImages_Leads_LeadId] FOREIGN KEY ([LeadId]) REFERENCES [dbo].[Leads]([Id]) ON DELETE CASCADE
                    );
                    CREATE INDEX [IX_LeadImages_LeadId] ON [dbo].[LeadImages] ([LeadId]);
                END
            ");
            startupLogger.LogInformation("SQL Server 'pricingdb' tables verified.");

            db.Database.ExecuteSqlRaw(@"
                IF OBJECT_ID(N'Products', N'U') IS NULL
                BEGIN
                    CREATE TABLE Products (
                        Id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        AdminId INT NULL,
                        Name NVARCHAR(200) NOT NULL,
                        Date DATETIME2 NULL,
                        Category NVARCHAR(200) NULL,
                        PlanType NVARCHAR(500) NULL,
                        PlanDetailsJson NVARCHAR(4000) NULL,
                        LicenseValidity NVARCHAR(100) NULL,
                        ServiceType NVARCHAR(100) NULL,
                        ProductCode NVARCHAR(100) NULL,
                        Description NVARCHAR(4000) NOT NULL,
                        Features NVARCHAR(4000) NOT NULL,
                        Price DECIMAL(18,2) NOT NULL,
                        TaxId INT NULL,
                        TaxName NVARCHAR(100) NULL,
                        TaxType NVARCHAR(20) NULL,
                        TaxRate DECIMAL(18,2) NOT NULL DEFAULT 0,
                        Url NVARCHAR(2048) NULL,
                        ImagePath NVARCHAR(500) NULL,
                        PdfPath NVARCHAR(500) NULL,
                        ShareToken NVARCHAR(64) NULL
                    );
                    CREATE INDEX IX_Products_AdminId ON Products (AdminId);
                    CREATE INDEX IX_Products_ProductCode ON Products (ProductCode);
                END

                IF COL_LENGTH('Products', 'ImagePath') IS NULL
                    ALTER TABLE Products ADD ImagePath NVARCHAR(500) NULL;
                IF COL_LENGTH('Products', 'PdfPath') IS NULL
                    ALTER TABLE Products ADD PdfPath NVARCHAR(500) NULL;
                IF COL_LENGTH('Products', 'Date') IS NULL
                    ALTER TABLE Products ADD Date DATETIME2 NULL;
                IF COL_LENGTH('Products', 'Category') IS NULL
                    ALTER TABLE Products ADD Category NVARCHAR(200) NULL;
                IF COL_LENGTH('Products', 'PlanType') IS NULL
                    ALTER TABLE Products ADD PlanType NVARCHAR(500) NULL;
                IF COL_LENGTH('Products', 'PlanDetailsJson') IS NULL
                    ALTER TABLE Products ADD PlanDetailsJson NVARCHAR(4000) NULL;
                IF COL_LENGTH('Products', 'LicenseValidity') IS NULL
                    ALTER TABLE Products ADD LicenseValidity NVARCHAR(100) NULL;
                IF COL_LENGTH('Products', 'ServiceType') IS NULL
                    ALTER TABLE Products ADD ServiceType NVARCHAR(100) NULL;
                IF COL_LENGTH('Products', 'ProductCode') IS NULL
                    ALTER TABLE Products ADD ProductCode NVARCHAR(100) NULL;
                IF COL_LENGTH('Products', 'TaxId') IS NULL
                    ALTER TABLE Products ADD TaxId INT NULL;
                IF COL_LENGTH('Products', 'TaxName') IS NULL
                    ALTER TABLE Products ADD TaxName NVARCHAR(100) NULL;
                IF COL_LENGTH('Products', 'TaxType') IS NULL
                    ALTER TABLE Products ADD TaxType NVARCHAR(20) NULL;
                IF COL_LENGTH('Products', 'TaxRate') IS NULL
                    ALTER TABLE Products ADD TaxRate DECIMAL(18,2) NOT NULL DEFAULT 0;
                IF COL_LENGTH('Products', 'ShareToken') IS NULL
                    ALTER TABLE Products ADD ShareToken NVARCHAR(64) NULL;

                IF OBJECT_ID(N'ProductCategoryOptions', N'U') IS NULL
                BEGIN
                    CREATE TABLE ProductCategoryOptions (
                        Id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        AdminId INT NULL,
                        Name NVARCHAR(200) NOT NULL,
                        CreatedAt DATETIME2 NOT NULL DEFAULT GETUTCDATE()
                    );
                    CREATE INDEX IX_ProductCategoryOptions_AdminId ON ProductCategoryOptions (AdminId);
                END

                IF OBJECT_ID(N'CompanySubCategoryOptions', N'U') IS NULL
                BEGIN
                    CREATE TABLE CompanySubCategoryOptions (
                        Id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        AdminId INT NULL,
                        CategoryName NVARCHAR(200) NOT NULL,
                        Name NVARCHAR(200) NOT NULL,
                        SortOrder INT NOT NULL DEFAULT 0,
                        CreatedAt DATETIME2 NOT NULL DEFAULT GETUTCDATE()
                    );
                    CREATE INDEX IX_CompanySubCategoryOptions_AdminId_CategoryName
                        ON CompanySubCategoryOptions (AdminId, CategoryName);
                END

                IF OBJECT_ID(N'ProductPlanOptions', N'U') IS NULL
                BEGIN
                    CREATE TABLE ProductPlanOptions (
                        Id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        AdminId INT NULL,
                        Name NVARCHAR(100) NOT NULL,
                        CreatedAt DATETIME2 NOT NULL DEFAULT GETUTCDATE()
                    );
                    CREATE INDEX IX_ProductPlanOptions_AdminId ON ProductPlanOptions (AdminId);
                END

                IF OBJECT_ID(N'ProductLicenseValidityOptions', N'U') IS NULL
                BEGIN
                    CREATE TABLE ProductLicenseValidityOptions (
                        Id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        AdminId INT NULL,
                        Name NVARCHAR(100) NOT NULL,
                        CreatedAt DATETIME2 NOT NULL DEFAULT GETUTCDATE()
                    );
                    CREATE INDEX IX_ProductLicenseValidityOptions_AdminId ON ProductLicenseValidityOptions (AdminId);
                END

                IF OBJECT_ID(N'ProductServiceTypeOptions', N'U') IS NULL
                BEGIN
                    CREATE TABLE ProductServiceTypeOptions (
                        Id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        AdminId INT NULL,
                        Name NVARCHAR(100) NOT NULL,
                        CreatedAt DATETIME2 NOT NULL DEFAULT GETUTCDATE()
                    );
                    CREATE INDEX IX_ProductServiceTypeOptions_AdminId ON ProductServiceTypeOptions (AdminId);
                END

                IF OBJECT_ID(N'ProductPlans', N'U') IS NULL
                BEGIN
                    CREATE TABLE ProductPlans (
                        Id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        ProductId INT NOT NULL,
                        PlanName NVARCHAR(150) NOT NULL,
                        Description NVARCHAR(2000) NOT NULL DEFAULT '',
                        SortOrder INT NOT NULL DEFAULT 0,
                        CONSTRAINT FK_ProductPlans_Products FOREIGN KEY (ProductId) REFERENCES Products(Id) ON DELETE CASCADE
                    );
                    CREATE INDEX IX_ProductPlans_ProductId ON ProductPlans (ProductId);
                END

                IF OBJECT_ID(N'ProductPlanPricings', N'U') IS NULL
                BEGIN
                    CREATE TABLE ProductPlanPricings (
                        Id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        ProductPlanId INT NOT NULL,
                        Duration NVARCHAR(100) NOT NULL,
                        Price DECIMAL(18,2) NOT NULL DEFAULT 0,
                        SortOrder INT NOT NULL DEFAULT 0,
                        CONSTRAINT FK_ProductPlanPricings_ProductPlans FOREIGN KEY (ProductPlanId) REFERENCES ProductPlans(Id) ON DELETE CASCADE
                    );
                    CREATE INDEX IX_ProductPlanPricings_ProductPlanId ON ProductPlanPricings (ProductPlanId);
                END
            ");

            db.Database.ExecuteSqlRaw(@"
                IF OBJECT_ID(N'PortfolioServices', N'U') IS NULL
                BEGIN
                    CREATE TABLE PortfolioServices (
                        Id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        AdminId INT NULL,
                        ProjectName NVARCHAR(200) NOT NULL,
                        Category NVARCHAR(200) NOT NULL,
                        Type NVARCHAR(20) NOT NULL,
                        Description NVARCHAR(4000) NOT NULL,
                        Features NVARCHAR(4000) NOT NULL,
                        Price DECIMAL(18,2) NOT NULL,
                        DemoLink NVARCHAR(2048) NULL,
                        ImagePath NVARCHAR(500) NULL
                    );
                    CREATE INDEX IX_PortfolioServices_AdminId ON PortfolioServices (AdminId);
                END

                IF COL_LENGTH('PortfolioServices', 'Category') IS NULL
                    ALTER TABLE PortfolioServices ADD Category NVARCHAR(200) NOT NULL
                        CONSTRAINT DF_PortfolioServices_Category DEFAULT N'';
                IF COL_LENGTH('PortfolioServices', 'ImagePath') IS NULL
                    ALTER TABLE PortfolioServices ADD ImagePath NVARCHAR(500) NULL;

                -- Add Service form: dynamic dropdown fields
                IF COL_LENGTH('PortfolioServices', 'TechStack') IS NULL
                    ALTER TABLE PortfolioServices ADD TechStack NVARCHAR(1000) NULL;
                IF COL_LENGTH('PortfolioServices', 'Platforms') IS NULL
                    ALTER TABLE PortfolioServices ADD Platforms NVARCHAR(500) NULL;
                IF COL_LENGTH('PortfolioServices', 'PricingRange') IS NULL
                    ALTER TABLE PortfolioServices ADD PricingRange NVARCHAR(100) NULL;
                IF COL_LENGTH('PortfolioServices', 'DeliveryTime') IS NULL
                    ALTER TABLE PortfolioServices ADD DeliveryTime NVARCHAR(100) NULL;

                IF OBJECT_ID(N'ServiceOptions', N'U') IS NULL
                BEGIN
                    CREATE TABLE ServiceOptions (
                        Id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        AdminId INT NULL,
                        Category NVARCHAR(30) NOT NULL,
                        Value NVARCHAR(100) NOT NULL,
                        SortOrder INT NOT NULL DEFAULT 0
                    );
                    CREATE INDEX IX_ServiceOptions_AdminId_Category ON ServiceOptions (AdminId, Category);
                END
            ");

            // Industry Management: dynamic categories and products
            db.Database.ExecuteSqlRaw(@"
                IF OBJECT_ID(N'IndustryCategories', N'U') IS NULL
                BEGIN
                    CREATE TABLE IndustryCategories (
                        Id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        AdminId INT NULL,
                        Name NVARCHAR(100) NOT NULL,
                        Icon NVARCHAR(50) NULL,
                        ImagePath NVARCHAR(500) NULL,
                        ShortDescription NVARCHAR(500) NULL,
                        FullDescription NVARCHAR(4000) NULL,
                        IsActive BIT NOT NULL DEFAULT 1,
                        SortOrder INT NOT NULL DEFAULT 0,
                        CreatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
                        UpdatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME()
                    );
                    CREATE INDEX IX_IndustryCategories_AdminId ON IndustryCategories (AdminId);
                END

                IF OBJECT_ID(N'IndustryProducts', N'U') IS NULL
                BEGIN
                    CREATE TABLE IndustryProducts (
                        Id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        AdminId INT NULL,
                        IndustryCategoryId INT NOT NULL,
                        Name NVARCHAR(200) NOT NULL,
                        ProductType NVARCHAR(50) NOT NULL,
                        ShortDescription NVARCHAR(500) NULL,
                        FullDescription NVARCHAR(MAX) NULL,
                        Features NVARCHAR(4000) NULL,
                        Modules NVARCHAR(4000) NULL,
                        Technologies NVARCHAR(1000) NULL,
                        Platforms NVARCHAR(500) NULL,
                        DemoUrl NVARCHAR(2048) NULL,
                        LiveUrl NVARCHAR(2048) NULL,
                        ImagePath NVARCHAR(500) NULL,
                        DevelopmentPrice DECIMAL(18,2) NULL,
                        MonthlyMaintenancePrice DECIMAL(18,2) NULL,
                        YearlyMaintenancePrice DECIMAL(18,2) NULL,
                        PricingType NVARCHAR(50) NULL,
                        PricingDetails NVARCHAR(2000) NULL,
                        Status NVARCHAR(20) NOT NULL DEFAULT N'Active',
                        CustomFieldsJson NVARCHAR(MAX) NULL,
                        SortOrder INT NOT NULL DEFAULT 0,
                        CreatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
                        UpdatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
                        CONSTRAINT FK_IndustryProducts_IndustryCategories FOREIGN KEY (IndustryCategoryId)
                            REFERENCES IndustryCategories(Id) ON DELETE CASCADE
                    );
                    CREATE INDEX IX_IndustryProducts_IndustryCategoryId ON IndustryProducts (IndustryCategoryId);
                    CREATE INDEX IX_IndustryProducts_AdminId ON IndustryProducts (AdminId);
                END

                -- Industry items: Service / Custom Software fields
                IF COL_LENGTH('IndustryProducts', 'Kind') IS NULL
                    ALTER TABLE IndustryProducts ADD Kind NVARCHAR(20) NOT NULL
                        CONSTRAINT DF_IndustryProducts_Kind DEFAULT N'Product';
                IF COL_LENGTH('IndustryProducts', 'DeliveryTime') IS NULL
                    ALTER TABLE IndustryProducts ADD DeliveryTime NVARCHAR(100) NULL;
                IF COL_LENGTH('IndustryProducts', 'RevisionsIncluded') IS NULL
                    ALTER TABLE IndustryProducts ADD RevisionsIncluded INT NULL;
                IF COL_LENGTH('IndustryProducts', 'SupportPeriod') IS NULL
                    ALTER TABLE IndustryProducts ADD SupportPeriod NVARCHAR(100) NULL;
                IF COL_LENGTH('IndustryProducts', 'Deliverables') IS NULL
                    ALTER TABLE IndustryProducts ADD Deliverables NVARCHAR(4000) NULL;
                IF COL_LENGTH('IndustryProducts', 'HourlyRate') IS NULL
                    ALTER TABLE IndustryProducts ADD HourlyRate DECIMAL(18,2) NULL;
                IF COL_LENGTH('IndustryProducts', 'DeploymentType') IS NULL
                    ALTER TABLE IndustryProducts ADD DeploymentType NVARCHAR(100) NULL;
                IF COL_LENGTH('IndustryProducts', 'UserLimit') IS NULL
                    ALTER TABLE IndustryProducts ADD UserLimit NVARCHAR(100) NULL;
                IF COL_LENGTH('IndustryProducts', 'Integrations') IS NULL
                    ALTER TABLE IndustryProducts ADD Integrations NVARCHAR(1000) NULL;
                IF COL_LENGTH('IndustryProducts', 'LicenseType') IS NULL
                    ALTER TABLE IndustryProducts ADD LicenseType NVARCHAR(50) NULL;
                IF COL_LENGTH('IndustryProducts', 'TaxId') IS NULL
                    ALTER TABLE IndustryProducts ADD TaxId INT NULL;
                IF COL_LENGTH('IndustryProducts', 'ProjectType') IS NULL
                    ALTER TABLE IndustryProducts ADD ProjectType NVARCHAR(100) NULL;
                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_IndustryProducts_Kind' AND object_id = OBJECT_ID(N'IndustryProducts'))
                    CREATE INDEX IX_IndustryProducts_Kind ON IndustryProducts (Kind);

                IF OBJECT_ID(N'IndustryCatalogSeeds', N'U') IS NULL
                BEGIN
                    CREATE TABLE IndustryCatalogSeeds (
                        Id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        OwnerKey INT NOT NULL,
                        SeededAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME()
                    );
                    CREATE UNIQUE INDEX IX_IndustryCatalogSeeds_OwnerKey ON IndustryCatalogSeeds (OwnerKey);
                END
            ");

            db.Database.ExecuteSqlRaw(@"
                IF OBJECT_ID(N'IndustryDemoLinks', N'U') IS NULL
                BEGIN
                    CREATE TABLE IndustryDemoLinks (
                        Id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        AdminId INT NULL,
                        Category NVARCHAR(200) NOT NULL,
                        DemoLink NVARCHAR(2048) NOT NULL,
                        ImagePath NVARCHAR(500) NULL
                    );
                    CREATE INDEX IX_IndustryDemoLinks_AdminId ON IndustryDemoLinks (AdminId);
                    CREATE INDEX IX_IndustryDemoLinks_AdminId_Category ON IndustryDemoLinks (AdminId, Category);
                END

                IF COL_LENGTH('IndustryDemoLinks', 'ImagePath') IS NULL
                    ALTER TABLE IndustryDemoLinks ADD ImagePath NVARCHAR(500) NULL;
            ");

            db.Database.ExecuteSqlRaw(@"
                IF OBJECT_ID(N'EmployeeSalaries', N'U') IS NULL
                BEGIN
                    CREATE TABLE EmployeeSalaries (
                        Id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        AdminId INT NOT NULL,
                        EmployeeId INT NOT NULL,
                        EmployeeName NVARCHAR(200) NOT NULL,
                        BasicSalary DECIMAL(18,2) NOT NULL,
                        Allowances DECIMAL(18,2) NOT NULL,
                        Deductions DECIMAL(18,2) NOT NULL,
                        EffectiveFrom DATETIME2 NOT NULL,
                        PaymentMethod NVARCHAR(40) NOT NULL,
                        Notes NVARCHAR(1000) NULL
                    );
                    CREATE UNIQUE INDEX IX_EmployeeSalaries_AdminId_EmployeeId
                        ON EmployeeSalaries (AdminId, EmployeeId);
                    CREATE INDEX IX_EmployeeSalaries_AdminId ON EmployeeSalaries (AdminId);
                END

                IF OBJECT_ID(N'PayrollRecords', N'U') IS NULL
                BEGIN
                    CREATE TABLE PayrollRecords (
                        Id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        AdminId INT NOT NULL,
                        EmployeeId INT NOT NULL,
                        EmployeeName NVARCHAR(200) NOT NULL,
                        PeriodYear INT NOT NULL,
                        PeriodMonth INT NOT NULL,
                        BasicSalary DECIMAL(18,2) NOT NULL,
                        Allowances DECIMAL(18,2) NOT NULL,
                        OvertimePay DECIMAL(18,2) NOT NULL,
                        Deductions DECIMAL(18,2) NOT NULL,
                        GrossPay DECIMAL(18,2) NOT NULL,
                        NetPay DECIMAL(18,2) NOT NULL,
                        Status NVARCHAR(20) NOT NULL,
                        ProcessedAt DATETIME2 NOT NULL,
                        PaidAt DATETIME2 NULL,
                        Notes NVARCHAR(1000) NULL
                    );
                    CREATE UNIQUE INDEX IX_PayrollRecords_AdminId_EmployeeId_PeriodYear_PeriodMonth
                        ON PayrollRecords (AdminId, EmployeeId, PeriodYear, PeriodMonth);
                    CREATE INDEX IX_PayrollRecords_AdminId ON PayrollRecords (AdminId);
                END

                IF OBJECT_ID(N'PayrollExpenses', N'U') IS NULL
                BEGIN
                    CREATE TABLE PayrollExpenses (
                        Id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        AdminId INT NOT NULL,
                        ExpenseDate DATETIME2 NOT NULL,
                        Category NVARCHAR(80) NOT NULL,
                        Description NVARCHAR(250) NOT NULL,
                        Amount DECIMAL(18,2) NOT NULL,
                        EmployeeId INT NULL,
                        EmployeeName NVARCHAR(200) NULL,
                        PaymentMethod NVARCHAR(40) NOT NULL,
                        Status NVARCHAR(20) NOT NULL,
                        Notes NVARCHAR(1000) NULL,
                        CreatedAt DATETIME2 NOT NULL
                    );
                    CREATE INDEX IX_PayrollExpenses_AdminId_ExpenseDate
                        ON PayrollExpenses (AdminId, ExpenseDate);
                END

                IF OBJECT_ID(N'OvertimeRequests', N'U') IS NULL
                BEGIN
                    CREATE TABLE OvertimeRequests (
                        Id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        AdminId INT NOT NULL,
                        EmployeeId INT NOT NULL,
                        EmployeeName NVARCHAR(200) NOT NULL,
                        WorkDate DATETIME2 NOT NULL,
                        Hours DECIMAL(8,2) NOT NULL,
                        HourlyRate DECIMAL(18,2) NOT NULL,
                        TotalAmount DECIMAL(18,2) NOT NULL,
                        Reason NVARCHAR(500) NOT NULL,
                        Status NVARCHAR(20) NOT NULL,
                        PayrollRecordId INT NULL,
                        ReviewedAt DATETIME2 NULL,
                        CreatedAt DATETIME2 NOT NULL,
                        CONSTRAINT FK_OvertimeRequests_PayrollRecords_PayrollRecordId
                            FOREIGN KEY (PayrollRecordId) REFERENCES PayrollRecords (Id)
                    );
                    CREATE INDEX IX_OvertimeRequests_AdminId_WorkDate
                        ON OvertimeRequests (AdminId, WorkDate);
                    CREATE INDEX IX_OvertimeRequests_PayrollRecordId
                        ON OvertimeRequests (PayrollRecordId);
                END
            ");

            db.Database.ExecuteSqlRaw(@"
                IF COL_LENGTH('Users', 'EmploymentType') IS NULL
                    ALTER TABLE Users ADD EmploymentType NVARCHAR(20) NULL;
                IF COL_LENGTH('Users', 'SalesTargetValue') IS NULL
                    ALTER TABLE Users ADD SalesTargetValue DECIMAL(18,2) NULL;
                IF COL_LENGTH('Users', 'MinimumTargetValue') IS NULL
                    ALTER TABLE Users ADD MinimumTargetValue DECIMAL(18,2) NULL;
                IF COL_LENGTH('Users', 'AchievedTargetValue') IS NULL
                    ALTER TABLE Users ADD AchievedTargetValue DECIMAL(18,2) NULL;
                IF COL_LENGTH('Users', 'BelowTargetCommissionPercent') IS NULL
                    ALTER TABLE Users ADD BelowTargetCommissionPercent DECIMAL(5,2) NULL;
                IF COL_LENGTH('Users', 'AtOrAboveTargetCommissionPercent') IS NULL
                    ALTER TABLE Users ADD AtOrAboveTargetCommissionPercent DECIMAL(5,2) NULL;
            ");

            try
            {
                db.Database.ExecuteSqlRaw(@"
                    IF COL_LENGTH('SubscriptionPlans', 'MaxProjects') IS NULL
                        ALTER TABLE SubscriptionPlans ADD MaxProjects INT NOT NULL DEFAULT 5;
                    IF COL_LENGTH('CompanySubscriptions', 'MaxProjects') IS NULL
                        ALTER TABLE CompanySubscriptions ADD MaxProjects INT NOT NULL DEFAULT 5;
                    IF COL_LENGTH('CompanySubscriptions', 'MaxUsers') IS NULL
                        ALTER TABLE CompanySubscriptions ADD MaxUsers INT NOT NULL DEFAULT 3;
                    IF COL_LENGTH('CompanySubscriptions', 'PlanPrice') IS NULL
                        ALTER TABLE CompanySubscriptions ADD PlanPrice DECIMAL(18,2) NOT NULL DEFAULT 0;
                    IF COL_LENGTH('CompanySubscriptions', 'PurchaseDate') IS NULL
                        ALTER TABLE CompanySubscriptions ADD PurchaseDate DATETIME2 NULL;
                    IF COL_LENGTH('CompanySubscriptions', 'PaymentStatus') IS NULL
                        ALTER TABLE CompanySubscriptions ADD PaymentStatus NVARCHAR(50) NOT NULL DEFAULT 'Pending';

                    UPDATE CompanySubscriptions SET MaxUsers = 15 WHERE PlanName LIKE '%Pro%' OR PlanName LIKE '%Professional%';
                    UPDATE CompanySubscriptions SET MaxUsers = 5 WHERE PlanName LIKE '%Starter%';
                    UPDATE CompanySubscriptions SET MaxUsers = 3 WHERE PlanName LIKE '%Trial%';
                ");
            }
            catch (Exception ex)
            {
                startupLogger.LogWarning(ex, "Column synchronization notice for SQL Server.");
            }

            LeadStore.SeedIfEmpty(db);
            SettingsStore.SeedIfEmpty(db, builder.Configuration, startupLogger);
            RoleStore.SeedIfEmpty(db);
            startupLogger.LogInformation("SQL Server 'pricingdb' seeded successfully.");
        }
        else
        {
            // If the database already contains tables (e.g. from schema.sql or an earlier migration name),
            // baseline __EFMigrationsHistory with the current initial migration so Migrate() won't attempt
            // to recreate existing tables and throw PostgresException 42P07.
            RunWithDbRetry(startupLogger, "pre-migration baseline", () =>
                BaselineExistingDatabaseIfNeeded(dbConn, startupLogger));

            startupLogger.LogInformation("Applying database migrations...");
            try
            {
                RunWithDbRetry(startupLogger, "database migrate", () => db.Database.Migrate());
                startupLogger.LogInformation("Database migrations applied successfully.");
            }
            catch (Exception migEx) when (IsRelationAlreadyExistsException(migEx))
            {
                startupLogger.LogWarning(
                    "One or more database tables already exist in PostgreSQL. " +
                    "Marking initial migration '20261015071435_InitialPg' as applied in '__EFMigrationsHistory' and continuing startup...");
                RunWithDbRetry(startupLogger, "mark migration applied", () =>
                    EnsureMigrationMarked(dbConn, "20261015071435_InitialPg", startupLogger));
            }

            // Ensure all required tables, columns, and indexes exist in PostgreSQL (even if migration was skipped due to baseline)
            DatabaseSchemaSync.EnsureAllTablesExist(dbConn, startupLogger);

            LeadStore.SeedIfEmpty(db);
            SettingsStore.SeedIfEmpty(db, builder.Configuration, startupLogger);
            RoleStore.SeedIfEmpty(db);
        }

        if (app.Environment.IsProduction())
        {
            var hasAdmin = db.Users.Any(u => u.Role == "Admin");
            var hasSeedCreds = !string.IsNullOrWhiteSpace(builder.Configuration["Seed:AdminEmail"]) &&
                               !string.IsNullOrWhiteSpace(builder.Configuration["Seed:AdminPassword"]);
            if (!hasAdmin && !hasSeedCreds)
            {
                startupLogger.LogWarning("WARNING: No administrator account exists in the database and no Seed credentials ('Seed:AdminEmail', 'Seed:AdminPassword') are configured. Administrator login will not be possible until Seed:AdminPassword is provided or an admin is manually created.");
            }
        }
    }
    catch (Exception ex)
    {
        var pgEx = ex as Npgsql.PostgresException
                ?? ex.InnerException as Npgsql.PostgresException;
        var npgsqlEx = ex as Npgsql.NpgsqlException
                    ?? ex.InnerException as Npgsql.NpgsqlException;
        var socketEx = (ex as System.Net.Sockets.SocketException)
                    ?? (ex.InnerException as System.Net.Sockets.SocketException)
                    ?? (npgsqlEx?.InnerException as System.Net.Sockets.SocketException);

        if (socketEx != null && socketEx.SocketErrorCode == System.Net.Sockets.SocketError.ConnectionRefused)
        {
            var dbConn = db.Database.GetDbConnection();
            startupLogger.LogCritical(
                "Failed to connect to PostgreSQL server at '{DataSource}'. Connection refused (SocketError 10061). " +
                "PostgreSQL is not running on port 5432. Please ensure the PostgreSQL server or container is running, " +
                "or configure the target database via 'DATABASE_URL' or 'ConnectionStrings:DefaultConnection'.",
                dbConn.DataSource);
        }
        else if (pgEx?.SqlState == "42P07")
        {
            startupLogger.LogCritical(
                "Database table already exists ({Message}). Ensure '__EFMigrationsHistory' has recorded '20261015071435_InitialPg' or run: " +
                "INSERT INTO \"__EFMigrationsHistory\" (\"MigrationId\", \"ProductVersion\") VALUES ('20261015071435_InitialPg', '9.0.4') ON CONFLICT DO NOTHING;",
                pgEx.MessageText);
        }
        else
        {
            startupLogger.LogCritical(ex, "Database migration or seeding failed. Stopping application startup.");
        }
        throw;
    }
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

// Swagger UI + swagger.json: exposed in Development or if explicitly enabled via config "Swagger:Enabled" = true
var swaggerEnabled = app.Environment.IsDevelopment() || builder.Configuration.GetValue<bool>("Swagger:Enabled");
if (swaggerEnabled)
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "CRM Lead Management API v1");
    });
}

// Health check endpoint (does not touch the database, reachable anonymously)
app.MapGet("/health", () => "OK").AllowAnonymous();

// Serve standard wwwroot files
app.UseStaticFiles();

// Serve uploads folder at /uploads so stored links remain functional even when mapped to a persistent volume
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(uploadsPath),
    RequestPath = "/uploads"
});

app.UseRouting();
app.UseCors("CorsPolicy");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

// Automatically stop and gate access when Free Trial finishes
app.UseMiddleware<CrmLeadManagement.Security.SubscriptionGateMiddleware>();

app.MapControllers();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();

static void RunWithDbRetry(ILogger logger, string operation, Action action)
{
    const int maxAttempts = 5;
    for (var attempt = 1; attempt <= maxAttempts; attempt++)
    {
        try
        {
            action();
            return;
        }
        catch (Exception ex) when (attempt < maxAttempts && IsTransientDbConnectionError(ex))
        {
            var delay = TimeSpan.FromSeconds(3 * attempt);
            logger.LogWarning(
                "Transient database error during {Operation} (attempt {Attempt}/{MaxAttempts}): {Message}. Retrying in {DelaySeconds}s...",
                operation, attempt, maxAttempts, ex.Message, delay.TotalSeconds);
            try { Npgsql.NpgsqlConnection.ClearAllPools(); } catch { /* ignore */ }
            Thread.Sleep(delay);
        }
    }
}

static bool IsTransientDbConnectionError(Exception ex)
{
    for (var current = ex; current != null; current = current.InnerException)
    {
        if (current is TimeoutException or System.IO.EndOfStreamException or System.Net.Sockets.SocketException)
            return true;
        if (current is Npgsql.PostgresException)
            return false;
        if (current is Npgsql.NpgsqlException)
            return true;
    }
    return false;
}

static void BaselineExistingDatabaseIfNeeded(System.Data.Common.DbConnection dbConn, ILogger logger)
{
    try
    {
        if (dbConn.State != System.Data.ConnectionState.Open)
        {
            dbConn.Open();
        }

        using var cmd = dbConn.CreateCommand();
        cmd.CommandText = @"
            CREATE TABLE IF NOT EXISTS ""__EFMigrationsHistory"" (
                ""MigrationId"" character varying(150) NOT NULL,
                ""ProductVersion"" character varying(32) NOT NULL,
                CONSTRAINT ""PK___EFMigrationsHistory"" PRIMARY KEY (""MigrationId"")
            );

            DO $$
            BEGIN
                IF EXISTS (
                    SELECT 1 FROM pg_class c
                    JOIN pg_namespace n ON n.oid = c.relnamespace
                    WHERE c.relname ILIKE 'FollowUpSettings'
                ) OR EXISTS (
                    SELECT 1 FROM information_schema.tables
                    WHERE lower(table_name) = 'followupsettings'
                ) THEN
                    IF NOT EXISTS (SELECT 1 FROM ""__EFMigrationsHistory"" WHERE ""MigrationId"" = '20261015071435_InitialPg') THEN
                        INSERT INTO ""__EFMigrationsHistory"" (""MigrationId"", ""ProductVersion"")
                        VALUES ('20261015071435_InitialPg', '9.0.4')
                        ON CONFLICT (""MigrationId"") DO NOTHING;
                    END IF;
                END IF;
            END $$;
        ";
        cmd.ExecuteNonQuery();
    }
    catch (Exception ex) when (!IsTransientDbConnectionError(ex))
    {
        logger.LogWarning(ex, "Pre-migration baseline check encountered an issue; proceeding with standard migration.");
    }
}

static void EnsureMigrationMarked(System.Data.Common.DbConnection dbConn, string migrationId, ILogger logger)
{
    try
    {
        if (dbConn.State != System.Data.ConnectionState.Open)
        {
            dbConn.Open();
        }

        using var cmd = dbConn.CreateCommand();
        cmd.CommandText = $@"
            CREATE TABLE IF NOT EXISTS ""__EFMigrationsHistory"" (
                ""MigrationId"" character varying(150) NOT NULL,
                ""ProductVersion"" character varying(32) NOT NULL,
                CONSTRAINT ""PK___EFMigrationsHistory"" PRIMARY KEY (""MigrationId"")
            );

            INSERT INTO ""__EFMigrationsHistory"" (""MigrationId"", ""ProductVersion"")
            VALUES ('{migrationId}', '9.0.4')
            ON CONFLICT (""MigrationId"") DO NOTHING;

            DELETE FROM ""__EFMigrationsHistory"" WHERE ""MigrationId"" = '20261013120000_InitialPostgres';
        ";
        cmd.ExecuteNonQuery();
        logger.LogInformation("Successfully baselined migration '{MigrationId}' in '__EFMigrationsHistory'.", migrationId);
    }
    catch (Exception ex)
    {
        logger.LogWarning(ex, "Failed to mark migration '{MigrationId}' in history table.", migrationId);
    }
}

static bool IsRelationAlreadyExistsException(Exception ex)
{
    var npgsqlEx = ex as Npgsql.NpgsqlException ?? ex.InnerException as Npgsql.NpgsqlException;
    if (npgsqlEx is Npgsql.PostgresException pgEx && pgEx.SqlState == "42P07")
    {
        return true;
    }
    if (ex.Message.Contains("already exists", StringComparison.OrdinalIgnoreCase) &&
        (ex.Message.Contains("relation", StringComparison.OrdinalIgnoreCase) || ex.Message.Contains("table", StringComparison.OrdinalIgnoreCase)))
    {
        return true;
    }
    return false;
}
