using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildingHub.Infrastructure.Migrations.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class InstallationAndRoutes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Tenant_Route",
                schema: "Tenancy",
                table: "Tenant");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LastSignInAt",
                schema: "Access",
                table: "UserAccount",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Route",
                schema: "Tenancy",
                table: "Tenant",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(40)",
                oldMaxLength: 40);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ArchivedAt",
                schema: "Tenancy",
                table: "Tenant",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DeleteAfter",
                schema: "Tenancy",
                table: "Tenant",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StatusReason",
                schema: "Tenancy",
                table: "Tenant",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PlatformSettings",
                schema: "System",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    InstalledAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LookupLimitPerDay = table.Column<int>(type: "int", nullable: false),
                    BotMessenger = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    BotUserName = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformSettings", x => x.Id);
                    table.CheckConstraint("CK_PlatformSettings_BotMessenger", "\"BotMessenger\" IN ('Bale', 'Telegram')");
                    table.CheckConstraint("CK_PlatformSettings_LookupLimitPerDay", "\"LookupLimitPerDay\" BETWEEN 1 AND 1000");
                    table.CheckConstraint("CK_PlatformSettings_Single", "\"Id\" = 1");
                });

            migrationBuilder.CreateTable(
                name: "TenantRoute",
                schema: "Tenancy",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    Route = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    RedirectRemovedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TenantRoute", x => x.Id);
                    table.CheckConstraint("CK_TenantRoute_Route", "\"Route\" COLLATE Latin1_General_100_BIN2 = LOWER(\"Route\")");
                    table.ForeignKey(
                        name: "FK_TenantRoute_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Tenant_Route",
                schema: "Tenancy",
                table: "Tenant",
                column: "Route",
                unique: true,
                filter: "\"Route\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_TenantRoute_Route",
                schema: "Tenancy",
                table: "TenantRoute",
                column: "Route",
                unique: true,
                filter: "\"RedirectRemovedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_TenantRoute_TenantId",
                schema: "Tenancy",
                table: "TenantRoute",
                column: "TenantId");

            // Every current route joins the route history, which keeps routes unique from now on (R-0023 FR-4).
            migrationBuilder.SqlInBatches("""
                INSERT INTO "Tenancy"."TenantRoute" ("TenantId", "Route", "CreatedAt")
                SELECT "Id", "Route", "CreatedAt" FROM "Tenancy"."Tenant" WHERE "Route" IS NOT NULL;
                """);

            // The installation's one settings row; an installation that already has an administrator is installed, so
            // its wizard stays closed (R-0023 FR-1).
            migrationBuilder.SqlInBatches("""
                INSERT INTO "System"."PlatformSettings" ("InstalledAt", "LookupLimitPerDay", "BotMessenger", "CreatedAt")
                SELECT CASE WHEN EXISTS (
                           SELECT 1 FROM "Access"."RoleAssignment" WHERE "TenantId" IS NULL AND "Role" = 'Administrator')
                       THEN SYSDATETIMEOFFSET() END,
                       60, 'Bale', SYSDATETIMEOFFSET();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Forward fix for buildings created without a route: they get a placeholder route, since the column was
            // required before this migration.
            migrationBuilder.SqlInBatches("""UPDATE "Tenancy"."Tenant" SET "Route" = CONCAT('building-', "Id") WHERE "Route" IS NULL;""");

            migrationBuilder.DropTable(
                name: "PlatformSettings",
                schema: "System");

            migrationBuilder.DropTable(
                name: "TenantRoute",
                schema: "Tenancy");

            migrationBuilder.DropIndex(
                name: "IX_Tenant_Route",
                schema: "Tenancy",
                table: "Tenant");

            migrationBuilder.DropColumn(
                name: "LastSignInAt",
                schema: "Access",
                table: "UserAccount");

            migrationBuilder.DropColumn(
                name: "ArchivedAt",
                schema: "Tenancy",
                table: "Tenant");

            migrationBuilder.DropColumn(
                name: "DeleteAfter",
                schema: "Tenancy",
                table: "Tenant");

            migrationBuilder.DropColumn(
                name: "StatusReason",
                schema: "Tenancy",
                table: "Tenant");

            migrationBuilder.AlterColumn<string>(
                name: "Route",
                schema: "Tenancy",
                table: "Tenant",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "nvarchar(40)",
                oldMaxLength: 40,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Tenant_Route",
                schema: "Tenancy",
                table: "Tenant",
                column: "Route",
                unique: true);
        }
    }
}
