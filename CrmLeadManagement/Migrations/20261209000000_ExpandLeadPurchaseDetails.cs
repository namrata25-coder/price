using CrmLeadManagement.Models;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CrmLeadManagement.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261209000000_ExpandLeadPurchaseDetails")]
public partial class ExpandLeadPurchaseDetails : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<decimal>(
            name: "PurchaseTaxRate",
            table: "Leads",
            type: "numeric(18,2)",
            precision: 18,
            scale: 2,
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "PurchaseTax",
            table: "Leads",
            type: "numeric(18,2)",
            precision: 18,
            scale: 2,
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "PurchaseTotalPrice",
            table: "Leads",
            type: "numeric(18,2)",
            precision: 18,
            scale: 2,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "PurchaseTaxName",
            table: "Leads",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "PurchaseCategory",
            table: "Leads",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "PurchaseProjectType",
            table: "Leads",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "PurchasePlatform",
            table: "Leads",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "PurchaseTechnologyStack",
            table: "Leads",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "PurchaseStartDate",
            table: "Leads",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "PurchaseEndDate",
            table: "Leads",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "PurchaseProductDate",
            table: "Leads",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "PurchaseExpectedDeliveryDate",
            table: "Leads",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "PurchaseProductAdditionalRequirements",
            table: "Leads",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "PurchaseAdditionalRequirements",
            table: "Leads",
            type: "text",
            nullable: true);

    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "PurchaseTaxRate", table: "Leads");
        migrationBuilder.DropColumn(name: "PurchaseTax", table: "Leads");
        migrationBuilder.DropColumn(name: "PurchaseTotalPrice", table: "Leads");
        migrationBuilder.DropColumn(name: "PurchaseTaxName", table: "Leads");
        migrationBuilder.DropColumn(name: "PurchaseCategory", table: "Leads");
        migrationBuilder.DropColumn(name: "PurchaseProjectType", table: "Leads");
        migrationBuilder.DropColumn(name: "PurchasePlatform", table: "Leads");
        migrationBuilder.DropColumn(name: "PurchaseTechnologyStack", table: "Leads");
        migrationBuilder.DropColumn(name: "PurchaseStartDate", table: "Leads");
        migrationBuilder.DropColumn(name: "PurchaseEndDate", table: "Leads");
        migrationBuilder.DropColumn(name: "PurchaseProductDate", table: "Leads");
        migrationBuilder.DropColumn(name: "PurchaseExpectedDeliveryDate", table: "Leads");
        migrationBuilder.DropColumn(name: "PurchaseProductAdditionalRequirements", table: "Leads");
        migrationBuilder.DropColumn(name: "PurchaseAdditionalRequirements", table: "Leads");
    }
}
