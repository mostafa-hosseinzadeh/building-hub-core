using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildingHub.Infrastructure.Migrations.PostgreSql.Migrations
{
    /// <inheritdoc />
    public partial class PlainBankNumbers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PaymentDetail_LookupKey",
                schema: "People",
                table: "PaymentDetail");

            migrationBuilder.DropColumn(
                name: "IsEncrypted",
                schema: "People",
                table: "PaymentDetail");

            migrationBuilder.DropColumn(
                name: "Last4",
                schema: "People",
                table: "PaymentDetail");

            migrationBuilder.DropColumn(
                name: "LookupKey",
                schema: "People",
                table: "PaymentDetail");

            migrationBuilder.DropColumn(
                name: "IsEncrypted",
                schema: "Treasury",
                table: "PaidTo");

            migrationBuilder.DropColumn(
                name: "Last4",
                schema: "Treasury",
                table: "PaidTo");

            migrationBuilder.DropColumn(
                name: "LookupKey",
                schema: "Treasury",
                table: "PaidTo");

            migrationBuilder.DropColumn(
                name: "IsEncrypted",
                schema: "Treasury",
                table: "MoneyAccountNumber");

            migrationBuilder.DropColumn(
                name: "Last4",
                schema: "Treasury",
                table: "MoneyAccountNumber");

            migrationBuilder.DropColumn(
                name: "LookupKey",
                schema: "Treasury",
                table: "MoneyAccountNumber");

            migrationBuilder.AlterColumn<string>(
                name: "Value",
                schema: "People",
                table: "PaymentDetail",
                type: "character varying(26)",
                maxLength: 26,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(500)",
                oldMaxLength: 500);

            migrationBuilder.AlterColumn<string>(
                name: "Value",
                schema: "Treasury",
                table: "PaidTo",
                type: "character varying(26)",
                maxLength: 26,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(500)",
                oldMaxLength: 500);

            migrationBuilder.AlterColumn<string>(
                name: "Value",
                schema: "Treasury",
                table: "MoneyAccountNumber",
                type: "character varying(26)",
                maxLength: 26,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(500)",
                oldMaxLength: 500);

            migrationBuilder.CreateIndex(
                name: "IX_PaymentDetail_Value",
                schema: "People",
                table: "PaymentDetail",
                columns: new[] { "TenantId", "Value" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PaymentDetail_Value",
                schema: "People",
                table: "PaymentDetail");

            migrationBuilder.AlterColumn<string>(
                name: "Value",
                schema: "People",
                table: "PaymentDetail",
                type: "character varying(500)",
                maxLength: 500,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(26)",
                oldMaxLength: 26);

            migrationBuilder.AddColumn<bool>(
                name: "IsEncrypted",
                schema: "People",
                table: "PaymentDetail",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Last4",
                schema: "People",
                table: "PaymentDetail",
                type: "character varying(4)",
                maxLength: 4,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "LookupKey",
                schema: "People",
                table: "PaymentDetail",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AlterColumn<string>(
                name: "Value",
                schema: "Treasury",
                table: "PaidTo",
                type: "character varying(500)",
                maxLength: 500,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(26)",
                oldMaxLength: 26);

            migrationBuilder.AddColumn<bool>(
                name: "IsEncrypted",
                schema: "Treasury",
                table: "PaidTo",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Last4",
                schema: "Treasury",
                table: "PaidTo",
                type: "character varying(4)",
                maxLength: 4,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "LookupKey",
                schema: "Treasury",
                table: "PaidTo",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AlterColumn<string>(
                name: "Value",
                schema: "Treasury",
                table: "MoneyAccountNumber",
                type: "character varying(500)",
                maxLength: 500,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(26)",
                oldMaxLength: 26);

            migrationBuilder.AddColumn<bool>(
                name: "IsEncrypted",
                schema: "Treasury",
                table: "MoneyAccountNumber",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Last4",
                schema: "Treasury",
                table: "MoneyAccountNumber",
                type: "character varying(4)",
                maxLength: 4,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "LookupKey",
                schema: "Treasury",
                table: "MoneyAccountNumber",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentDetail_LookupKey",
                schema: "People",
                table: "PaymentDetail",
                columns: new[] { "TenantId", "LookupKey" });
        }
    }
}
