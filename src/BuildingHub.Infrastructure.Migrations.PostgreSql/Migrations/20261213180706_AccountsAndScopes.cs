using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace BuildingHub.Infrastructure.Migrations.PostgreSql.Migrations
{
    /// <inheritdoc />
    public partial class AccountsAndScopes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(AccountsAndScopesSql.PhonesUp);

            migrationBuilder.DropIndex(
                name: "IX_UserAccount_PhoneNumber",
                schema: "Access",
                table: "UserAccount");

            migrationBuilder.AlterColumn<string>(
                name: "PhoneNumber",
                schema: "Access",
                table: "UserAccount",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20,
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PreferredCalendar",
                schema: "Access",
                table: "UserAccount",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PreferredCurrencyUnit",
                schema: "Access",
                table: "UserAccount",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PreferredDigits",
                schema: "Access",
                table: "UserAccount",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PreferredLanguage",
                schema: "Access",
                table: "UserAccount",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Channel",
                schema: "Audit",
                table: "AuditEvent",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "Web");

            migrationBuilder.CreateTable(
                name: "AccessCode",
                schema: "Access",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    Purpose = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    CodeHash = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UsedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccessCode", x => x.Id);
                    table.CheckConstraint("CK_AccessCode_Purpose", "\"Purpose\" IN ('Invitation', 'PasswordReset')");
                    table.ForeignKey(
                        name: "FK_AccessCode_UserAccount_UserId",
                        column: x => x.UserId,
                        principalSchema: "Access",
                        principalTable: "UserAccount",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_UserAccount_PhoneNumber",
                schema: "Access",
                table: "UserAccount",
                column: "PhoneNumber",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_UserAccount_PhoneNumber",
                schema: "Access",
                table: "UserAccount",
                sql: "\"PhoneNumber\" LIKE '+%'");

            migrationBuilder.AddCheckConstraint(
                name: "CK_UserAccount_PreferredCalendar",
                schema: "Access",
                table: "UserAccount",
                sql: "\"PreferredCalendar\" IS NULL OR \"PreferredCalendar\" IN ('Jalali', 'Gregorian')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_UserAccount_PreferredCurrencyUnit",
                schema: "Access",
                table: "UserAccount",
                sql: "\"PreferredCurrencyUnit\" IS NULL OR \"PreferredCurrencyUnit\" IN ('Irr', 'Irt')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_UserAccount_PreferredDigits",
                schema: "Access",
                table: "UserAccount",
                sql: "\"PreferredDigits\" IS NULL OR \"PreferredDigits\" IN ('Western', 'Persian')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_UserAccount_PreferredLanguage",
                schema: "Access",
                table: "UserAccount",
                sql: "\"PreferredLanguage\" IS NULL OR \"PreferredLanguage\" IN ('Fa', 'En')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AuditEvent_Channel",
                schema: "Audit",
                table: "AuditEvent",
                sql: "\"Channel\" IN ('Web', 'Telegram', 'Bale', 'System')");

            migrationBuilder.CreateIndex(
                name: "IX_AccessCode_UserId",
                schema: "Access",
                table: "AccessCode",
                column: "UserId",
                filter: "\"UsedAt\" IS NULL AND \"RevokedAt\" IS NULL");

            migrationBuilder.Sql(AccountsAndScopesSql.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(AccountsAndScopesSql.Down);

            migrationBuilder.DropTable(
                name: "AccessCode",
                schema: "Access");

            migrationBuilder.DropIndex(
                name: "IX_UserAccount_PhoneNumber",
                schema: "Access",
                table: "UserAccount");

            migrationBuilder.DropCheckConstraint(
                name: "CK_UserAccount_PhoneNumber",
                schema: "Access",
                table: "UserAccount");

            migrationBuilder.DropCheckConstraint(
                name: "CK_UserAccount_PreferredCalendar",
                schema: "Access",
                table: "UserAccount");

            migrationBuilder.DropCheckConstraint(
                name: "CK_UserAccount_PreferredCurrencyUnit",
                schema: "Access",
                table: "UserAccount");

            migrationBuilder.DropCheckConstraint(
                name: "CK_UserAccount_PreferredDigits",
                schema: "Access",
                table: "UserAccount");

            migrationBuilder.DropCheckConstraint(
                name: "CK_UserAccount_PreferredLanguage",
                schema: "Access",
                table: "UserAccount");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AuditEvent_Channel",
                schema: "Audit",
                table: "AuditEvent");

            migrationBuilder.DropColumn(
                name: "PreferredCalendar",
                schema: "Access",
                table: "UserAccount");

            migrationBuilder.DropColumn(
                name: "PreferredCurrencyUnit",
                schema: "Access",
                table: "UserAccount");

            migrationBuilder.DropColumn(
                name: "PreferredDigits",
                schema: "Access",
                table: "UserAccount");

            migrationBuilder.DropColumn(
                name: "PreferredLanguage",
                schema: "Access",
                table: "UserAccount");

            migrationBuilder.DropColumn(
                name: "Channel",
                schema: "Audit",
                table: "AuditEvent");

            migrationBuilder.AlterColumn<string>(
                name: "PhoneNumber",
                schema: "Access",
                table: "UserAccount",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(16)",
                oldMaxLength: 16);

            migrationBuilder.CreateIndex(
                name: "IX_UserAccount_PhoneNumber",
                schema: "Access",
                table: "UserAccount",
                column: "PhoneNumber",
                unique: true,
                filter: "\"PhoneNumber\" IS NOT NULL");

            migrationBuilder.Sql(AccountsAndScopesSql.PhonesDown);
        }
    }
}
