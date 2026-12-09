using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace CrmLeadManagement.Migrations
{
    /// <inheritdoc />
    public partial class AddRequirementAttachmentColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AttachmentFileName",
                table: "RequirementEntry",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AttachmentPath",
                table: "RequirementEntry",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Category",
                table: "Products",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "Date",
                table: "Products",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LicenseValidity",
                table: "Products",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PdfPath",
                table: "Products",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PlanDetailsJson",
                table: "Products",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PlanType",
                table: "Products",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProductCode",
                table: "Products",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ServiceType",
                table: "Products",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ShareToken",
                table: "Products",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TaxId",
                table: "Products",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TaxName",
                table: "Products",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "TaxRate",
                table: "Products",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "TaxType",
                table: "Products",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DeliveryTime",
                table: "PortfolioServices",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ImagePath",
                table: "PortfolioServices",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Platforms",
                table: "PortfolioServices",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PricingRange",
                table: "PortfolioServices",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TechStack",
                table: "PortfolioServices",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ImagePath",
                table: "IndustryDemoLinks",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NextFollowUpDate",
                table: "FollowUpEntry",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "IndustryCatalogSeeds",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OwnerKey = table.Column<int>(type: "integer", nullable: false),
                    SeededAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IndustryCatalogSeeds", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "IndustryCategories",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AdminId = table.Column<int>(type: "integer", nullable: true),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Icon = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    ImagePath = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ShortDescription = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    FullDescription = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IndustryCategories", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ProductCategoryOptions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AdminId = table.Column<int>(type: "integer", nullable: true),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductCategoryOptions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ProductLicenseValidityOptions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AdminId = table.Column<int>(type: "integer", nullable: true),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductLicenseValidityOptions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ProductPlanOptions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AdminId = table.Column<int>(type: "integer", nullable: true),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductPlanOptions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ProductPlans",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ProductId = table.Column<int>(type: "integer", nullable: false),
                    PlanName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductPlans", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProductPlans_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ProductServiceTypeOptions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AdminId = table.Column<int>(type: "integer", nullable: true),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductServiceTypeOptions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ServiceOptions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AdminId = table.Column<int>(type: "integer", nullable: true),
                    Category = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Value = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ServiceOptions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "IndustryProducts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AdminId = table.Column<int>(type: "integer", nullable: true),
                    TaxId = table.Column<int>(type: "integer", nullable: true),
                    IndustryCategoryId = table.Column<int>(type: "integer", nullable: false),
                    Kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ProductType = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    ShortDescription = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    FullDescription = table.Column<string>(type: "character varying(8000)", maxLength: 8000, nullable: true),
                    Features = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Modules = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Technologies = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Platforms = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    DemoUrl = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    LiveUrl = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    ImagePath = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    DevelopmentPrice = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    MonthlyMaintenancePrice = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    YearlyMaintenancePrice = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    PricingType = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    PricingDetails = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CustomFieldsJson = table.Column<string>(type: "character varying(8000)", maxLength: 8000, nullable: true),
                    DeliveryTime = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    RevisionsIncluded = table.Column<int>(type: "integer", nullable: true),
                    SupportPeriod = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Deliverables = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    HourlyRate = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    DeploymentType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ProjectType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    UserLimit = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Integrations = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    LicenseType = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IndustryProducts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_IndustryProducts_IndustryCategories_IndustryCategoryId",
                        column: x => x.IndustryCategoryId,
                        principalTable: "IndustryCategories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ProductPlanPricings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ProductPlanId = table.Column<int>(type: "integer", nullable: false),
                    Duration = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductPlanPricings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProductPlanPricings_ProductPlans_ProductPlanId",
                        column: x => x.ProductPlanId,
                        principalTable: "ProductPlans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Products_ProductCode",
                table: "Products",
                column: "ProductCode");

            migrationBuilder.CreateIndex(
                name: "IX_IndustryCatalogSeeds_OwnerKey",
                table: "IndustryCatalogSeeds",
                column: "OwnerKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_IndustryCategories_AdminId",
                table: "IndustryCategories",
                column: "AdminId");

            migrationBuilder.CreateIndex(
                name: "IX_IndustryProducts_AdminId",
                table: "IndustryProducts",
                column: "AdminId");

            migrationBuilder.CreateIndex(
                name: "IX_IndustryProducts_IndustryCategoryId",
                table: "IndustryProducts",
                column: "IndustryCategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductCategoryOptions_AdminId",
                table: "ProductCategoryOptions",
                column: "AdminId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductLicenseValidityOptions_AdminId",
                table: "ProductLicenseValidityOptions",
                column: "AdminId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductPlanOptions_AdminId",
                table: "ProductPlanOptions",
                column: "AdminId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductPlanPricings_ProductPlanId",
                table: "ProductPlanPricings",
                column: "ProductPlanId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductPlans_ProductId",
                table: "ProductPlans",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductServiceTypeOptions_AdminId",
                table: "ProductServiceTypeOptions",
                column: "AdminId");

            migrationBuilder.CreateIndex(
                name: "IX_ServiceOptions_AdminId_Category",
                table: "ServiceOptions",
                columns: new[] { "AdminId", "Category" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "IndustryCatalogSeeds");

            migrationBuilder.DropTable(
                name: "IndustryProducts");

            migrationBuilder.DropTable(
                name: "ProductCategoryOptions");

            migrationBuilder.DropTable(
                name: "ProductLicenseValidityOptions");

            migrationBuilder.DropTable(
                name: "ProductPlanOptions");

            migrationBuilder.DropTable(
                name: "ProductPlanPricings");

            migrationBuilder.DropTable(
                name: "ProductServiceTypeOptions");

            migrationBuilder.DropTable(
                name: "ServiceOptions");

            migrationBuilder.DropTable(
                name: "IndustryCategories");

            migrationBuilder.DropTable(
                name: "ProductPlans");

            migrationBuilder.DropIndex(
                name: "IX_Products_ProductCode",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "AttachmentFileName",
                table: "RequirementEntry");

            migrationBuilder.DropColumn(
                name: "AttachmentPath",
                table: "RequirementEntry");

            migrationBuilder.DropColumn(
                name: "Category",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "Date",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "LicenseValidity",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "PdfPath",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "PlanDetailsJson",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "PlanType",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "ProductCode",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "ServiceType",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "ShareToken",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "TaxId",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "TaxName",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "TaxRate",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "TaxType",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "DeliveryTime",
                table: "PortfolioServices");

            migrationBuilder.DropColumn(
                name: "ImagePath",
                table: "PortfolioServices");

            migrationBuilder.DropColumn(
                name: "Platforms",
                table: "PortfolioServices");

            migrationBuilder.DropColumn(
                name: "PricingRange",
                table: "PortfolioServices");

            migrationBuilder.DropColumn(
                name: "TechStack",
                table: "PortfolioServices");

            migrationBuilder.DropColumn(
                name: "ImagePath",
                table: "IndustryDemoLinks");

            migrationBuilder.DropColumn(
                name: "NextFollowUpDate",
                table: "FollowUpEntry");
        }
    }
}
