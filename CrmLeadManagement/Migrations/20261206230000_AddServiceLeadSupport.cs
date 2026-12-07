using CrmLeadManagement.Models;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CrmLeadManagement.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261206230000_AddServiceLeadSupport")]
public partial class AddServiceLeadSupport : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE "Leads" ADD COLUMN IF NOT EXISTS "ServiceDetailsJson" text;
            ALTER TABLE "Leads" ADD COLUMN IF NOT EXISTS "ServiceId" integer;
            CREATE INDEX IF NOT EXISTS "IX_Leads_ServiceId" ON "Leads" ("ServiceId");
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Leads_ServiceId",
            table: "Leads");

        migrationBuilder.DropColumn(name: "ServiceDetailsJson", table: "Leads");
        migrationBuilder.DropColumn(name: "ServiceId", table: "Leads");
    }
}
