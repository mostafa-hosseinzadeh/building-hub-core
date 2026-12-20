using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildingHub.Infrastructure.Migrations.PostgreSql.Migrations
{
    /// <inheritdoc />
    public partial class BillingDepositAccount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DepositAccountHolder",
                schema: "Billing",
                table: "BillingSettings",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DepositIban",
                schema: "Billing",
                table: "BillingSettings",
                type: "character varying(26)",
                unicode: false,
                maxLength: 26,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_BillingSettings_DepositAccount",
                schema: "Billing",
                table: "BillingSettings",
                sql: "(\"DepositIban\" IS NULL AND \"DepositAccountHolder\" IS NULL) OR (\"DepositIban\" IS NOT NULL AND \"DepositAccountHolder\" IS NOT NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_BillingSettings_DepositAccount",
                schema: "Billing",
                table: "BillingSettings");

            migrationBuilder.DropColumn(
                name: "DepositAccountHolder",
                schema: "Billing",
                table: "BillingSettings");

            migrationBuilder.DropColumn(
                name: "DepositIban",
                schema: "Billing",
                table: "BillingSettings");
        }
    }
}
