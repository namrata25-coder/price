using CrmLeadManagement.Models;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CrmLeadManagement.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261206224323_AddProductLeadSupport")]
public partial class AddProductLeadSupport : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Address",
            table: "Leads",
            type: "character varying(500)",
            maxLength: 500,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "City",
            table: "Leads",
            type: "character varying(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "Country",
            table: "Leads",
            type: "character varying(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "ProductDetailsJson",
            table: "Leads",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "ProductId",
            table: "Leads",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "State",
            table: "Leads",
            type: "character varying(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_Leads_ProductId",
            table: "Leads",
            column: "ProductId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Leads_ProductId",
            table: "Leads");

        migrationBuilder.DropColumn(name: "Address", table: "Leads");
        migrationBuilder.DropColumn(name: "City", table: "Leads");
        migrationBuilder.DropColumn(name: "Country", table: "Leads");
        migrationBuilder.DropColumn(name: "ProductDetailsJson", table: "Leads");
        migrationBuilder.DropColumn(name: "ProductId", table: "Leads");
        migrationBuilder.DropColumn(name: "State", table: "Leads");
    }
}
