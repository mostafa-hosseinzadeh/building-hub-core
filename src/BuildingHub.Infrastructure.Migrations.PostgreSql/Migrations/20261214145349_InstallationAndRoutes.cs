using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace BuildingHub.Infrastructure.Migrations.PostgreSql.Migrations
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
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Route",
                schema: "Tenancy",
                table: "Tenant",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(40)",
                oldMaxLength: 40);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ArchivedAt",
                schema: "Tenancy",
                table: "Tenant",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DeleteAfter",
                schema: "Tenancy",
                table: "Tenant",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StatusReason",
                schema: "Tenancy",
                table: "Tenant",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PlatformSettings",
                schema: "System",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    InstalledAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LookupLimitPerDay = table.Column<int>(type: "integer", nullable: false),
                    BotMessenger = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    BotUserName = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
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
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    Route = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    RedirectRemovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TenantRoute", x => x.Id);
                    table.CheckConstraint("CK_TenantRoute_Route", "\"Route\" = LOWER(\"Route\")");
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
            migrationBuilder.Sql("""
                INSERT INTO "Tenancy"."TenantRoute" ("TenantId", "Route", "CreatedAt")
                SELECT "Id", "Route", "CreatedAt" FROM "Tenancy"."Tenant" WHERE "Route" IS NOT NULL;
                """);

            // The installation's one settings row; an installation that already has an administrator is installed, so
            // its wizard stays closed (R-0023 FR-1).
            migrationBuilder.Sql("""
                INSERT INTO "System"."PlatformSettings" ("InstalledAt", "LookupLimitPerDay", "BotMessenger", "CreatedAt")
                SELECT CASE WHEN EXISTS (
                           SELECT 1 FROM "Access"."RoleAssignment" WHERE "TenantId" IS NULL AND "Role" = 'Administrator')
                       THEN now() END,
                       60, 'Bale', now();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Forward fix for buildings created without a route: they get a placeholder route, since the column was
            // required before this migration.
            migrationBuilder.Sql("""UPDATE "Tenancy"."Tenant" SET "Route" = 'building-' || "Id"::text WHERE "Route" IS NULL;""");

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
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "character varying(40)",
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
