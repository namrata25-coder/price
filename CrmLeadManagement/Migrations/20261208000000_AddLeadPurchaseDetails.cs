using CrmLeadManagement.Models;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CrmLeadManagement.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261208000000_AddLeadPurchaseDetails")]
public partial class AddLeadPurchaseDetails : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "PurchaseType",
            table: "Leads",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "PurchaseItemId",
            table: "Leads",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "PurchaseItemName",
            table: "Leads",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "PurchaseDescription",
            table: "Leads",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "PurchaseFeatures",
            table: "Leads",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "PurchasePrice",
            table: "Leads",
            type: "numeric",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "PurchaseQuantity",
            table: "Leads",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "PurchaseDuration",
            table: "Leads",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "CustomRequirements",
            table: "Leads",
            type: "text",
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "PurchaseType", table: "Leads");
        migrationBuilder.DropColumn(name: "PurchaseItemId", table: "Leads");
        migrationBuilder.DropColumn(name: "PurchaseItemName", table: "Leads");
        migrationBuilder.DropColumn(name: "PurchaseDescription", table: "Leads");
        migrationBuilder.DropColumn(name: "PurchaseFeatures", table: "Leads");
        migrationBuilder.DropColumn(name: "PurchasePrice", table: "Leads");
        migrationBuilder.DropColumn(name: "PurchaseQuantity", table: "Leads");
        migrationBuilder.DropColumn(name: "PurchaseDuration", table: "Leads");
        migrationBuilder.DropColumn(name: "CustomRequirements", table: "Leads");
    }
}
