using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace BuildingHub.Infrastructure.Migrations.PostgreSql.Migrations
{
    /// <inheritdoc />
    public partial class Subscriptions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "Billing");

            migrationBuilder.CreateTable(
                name: "BillingSettings",
                schema: "Billing",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SubscriptionRequired = table.Column<bool>(type: "boolean", nullable: false),
                    TrialDays = table.Column<int>(type: "integer", nullable: false, defaultValue: 30),
                    GraceDays = table.Column<int>(type: "integer", nullable: false, defaultValue: 7),
                    FreeBelowApartments = table.Column<int>(type: "integer", nullable: true),
                    MonthBasis = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    MonthBasisSetAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BillingSettings", x => x.Id);
                    table.CheckConstraint("CK_BillingSettings_FreeBelowApartments", "\"FreeBelowApartments\" IS NULL OR \"FreeBelowApartments\" BETWEEN 1 AND 100000");
                    table.CheckConstraint("CK_BillingSettings_GraceDays", "\"GraceDays\" BETWEEN 0 AND 90");
                    table.CheckConstraint("CK_BillingSettings_MonthBasis", "\"MonthBasis\" IN ('Jalali', 'Gregorian')");
                    table.CheckConstraint("CK_BillingSettings_Single", "\"Id\" = 1");
                    table.CheckConstraint("CK_BillingSettings_TrialDays", "\"TrialDays\" BETWEEN 0 AND 366");
                });

            migrationBuilder.CreateTable(
                name: "Subscription",
                schema: "Billing",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    Required = table.Column<bool>(type: "boolean", nullable: true),
                    TrialStartedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    TrialEndsOn = table.Column<DateOnly>(type: "date", nullable: true),
                    PaidThrough = table.Column<DateOnly>(type: "date", nullable: true),
                    RemindedFor = table.Column<DateOnly>(type: "date", nullable: true),
                    RemindedDaysBefore = table.Column<int>(type: "integer", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Subscription", x => x.Id);
                    table.UniqueConstraint("AK_Subscription_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_Subscription_Reminder", "(\"RemindedFor\" IS NULL AND \"RemindedDaysBefore\" IS NULL) OR (\"RemindedFor\" IS NOT NULL AND \"RemindedDaysBefore\" IS NOT NULL)");
                    table.CheckConstraint("CK_Subscription_Trial", "(\"TrialStartedOn\" IS NULL AND \"TrialEndsOn\" IS NULL) OR (\"TrialStartedOn\" IS NOT NULL AND \"TrialEndsOn\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_Subscription_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SubscriptionClaim",
                schema: "Billing",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    Kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ApartmentCount = table.Column<int>(type: "integer", nullable: false),
                    PricePerApartmentMonth = table.Column<long>(type: "bigint", nullable: false),
                    Fee = table.Column<long>(type: "bigint", nullable: false),
                    Amount = table.Column<long>(type: "bigint", nullable: false),
                    PaidOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    RegisteredOn = table.Column<DateOnly>(type: "date", nullable: false),
                    RegisteredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RegisteredByUserId = table.Column<long>(type: "bigint", nullable: false),
                    TicketId = table.Column<long>(type: "bigint", nullable: false),
                    State = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DecidedByUserId = table.Column<long>(type: "bigint", nullable: true),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SubscriptionClaim", x => x.Id);
                    table.UniqueConstraint("AK_SubscriptionClaim_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_SubscriptionClaim_Amounts", "\"Amount\" > 0 AND \"Fee\" >= 0 AND \"ApartmentCount\" >= 0");
                    table.CheckConstraint("CK_SubscriptionClaim_Decision", "(\"State\" IN ('Submitted', 'NeedsInformation') AND \"DecidedAt\" IS NULL AND \"DecidedByUserId\" IS NULL) OR (\"State\" IN ('Accepted', 'Rejected') AND \"DecidedAt\" IS NOT NULL AND \"DecidedByUserId\" IS NOT NULL)");
                    table.CheckConstraint("CK_SubscriptionClaim_Kind", "\"Kind\" IN ('Monthly', 'Quarterly', 'Annual')");
                    table.CheckConstraint("CK_SubscriptionClaim_Reason", "\"State\" <> 'Rejected' OR \"Reason\" IS NOT NULL");
                    table.CheckConstraint("CK_SubscriptionClaim_State", "\"State\" IN ('Submitted', 'NeedsInformation', 'Accepted', 'Rejected')");
                    table.ForeignKey(
                        name: "FK_SubscriptionClaim_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SubscriptionClaim_Ticket_TenantId_TicketId",
                        columns: x => new { x.TenantId, x.TicketId },
                        principalSchema: "Support",
                        principalTable: "Ticket",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SubscriptionClaim_UserAccount_DecidedByUserId",
                        column: x => x.DecidedByUserId,
                        principalSchema: "Access",
                        principalTable: "UserAccount",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SubscriptionClaim_UserAccount_RegisteredByUserId",
                        column: x => x.RegisteredByUserId,
                        principalSchema: "Access",
                        principalTable: "UserAccount",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SubscriptionPrice",
                schema: "Billing",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    PricePerApartmentMonth = table.Column<long>(type: "bigint", nullable: false),
                    Offered = table.Column<bool>(type: "boolean", nullable: false),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    SetByUserId = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SubscriptionPrice", x => x.Id);
                    table.CheckConstraint("CK_SubscriptionPrice_Kind", "\"Kind\" IN ('Monthly', 'Quarterly', 'Annual')");
                    table.CheckConstraint("CK_SubscriptionPrice_Price", "\"PricePerApartmentMonth\" BETWEEN 0 AND 1000000000000");
                    table.ForeignKey(
                        name: "FK_SubscriptionPrice_UserAccount_SetByUserId",
                        column: x => x.SetByUserId,
                        principalSchema: "Access",
                        principalTable: "UserAccount",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SubscriptionPeriod",
                schema: "Billing",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    ClaimId = table.Column<long>(type: "bigint", nullable: false),
                    Kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    StartsOn = table.Column<DateOnly>(type: "date", nullable: false),
                    EndsOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Fee = table.Column<long>(type: "bigint", nullable: false),
                    Amount = table.Column<long>(type: "bigint", nullable: false),
                    AcceptedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    AcceptedByUserId = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SubscriptionPeriod", x => x.Id);
                    table.UniqueConstraint("AK_SubscriptionPeriod_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_SubscriptionPeriod_Dates", "\"EndsOn\" >= \"StartsOn\"");
                    table.CheckConstraint("CK_SubscriptionPeriod_Kind", "\"Kind\" IN ('Monthly', 'Quarterly', 'Annual')");
                    table.ForeignKey(
                        name: "FK_SubscriptionPeriod_SubscriptionClaim_TenantId_ClaimId",
                        columns: x => new { x.TenantId, x.ClaimId },
                        principalSchema: "Billing",
                        principalTable: "SubscriptionClaim",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SubscriptionPeriod_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SubscriptionPeriod_UserAccount_AcceptedByUserId",
                        column: x => x.AcceptedByUserId,
                        principalSchema: "Access",
                        principalTable: "UserAccount",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Subscription_TenantId",
                schema: "Billing",
                table: "Subscription",
                column: "TenantId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionClaim_DecidedByUserId",
                schema: "Billing",
                table: "SubscriptionClaim",
                column: "DecidedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionClaim_Open",
                schema: "Billing",
                table: "SubscriptionClaim",
                column: "TenantId",
                unique: true,
                filter: "\"State\" IN ('Submitted', 'NeedsInformation')");

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionClaim_RegisteredAt",
                schema: "Billing",
                table: "SubscriptionClaim",
                column: "RegisteredAt");

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionClaim_RegisteredByUserId",
                schema: "Billing",
                table: "SubscriptionClaim",
                column: "RegisteredByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionClaim_TenantId_TicketId",
                schema: "Billing",
                table: "SubscriptionClaim",
                columns: new[] { "TenantId", "TicketId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionPeriod_AcceptedByUserId",
                schema: "Billing",
                table: "SubscriptionPeriod",
                column: "AcceptedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionPeriod_TenantId_ClaimId",
                schema: "Billing",
                table: "SubscriptionPeriod",
                columns: new[] { "TenantId", "ClaimId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionPeriod_TenantId_StartsOn",
                schema: "Billing",
                table: "SubscriptionPeriod",
                columns: new[] { "TenantId", "StartsOn" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionPrice_Kind_EffectiveFrom",
                schema: "Billing",
                table: "SubscriptionPrice",
                columns: new[] { "Kind", "EffectiveFrom" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionPrice_SetByUserId",
                schema: "Billing",
                table: "SubscriptionPrice",
                column: "SetByUserId");

            // The installation's one billing settings row: subscriptions not required until the administrator turns
            // them on, and the month basis Jalali, fixed for an installation that is installed already (R-0026).
            migrationBuilder.Sql("""
                INSERT INTO "Billing"."BillingSettings" ("SubscriptionRequired", "TrialDays", "GraceDays", "MonthBasis", "MonthBasisSetAt", "CreatedAt")
                SELECT FALSE, 30, 7, 'Jalali', "InstalledAt", now() FROM "System"."PlatformSettings";
                """);

            // Every building has a subscription row; trials of existing buildings start at their next check.
            migrationBuilder.Sql("""
                INSERT INTO "Billing"."Subscription" ("TenantId", "CreatedAt")
                SELECT "Id", now() FROM "Tenancy"."Tenant";
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BillingSettings",
                schema: "Billing");

            migrationBuilder.DropTable(
                name: "Subscription",
                schema: "Billing");

            migrationBuilder.DropTable(
                name: "SubscriptionPeriod",
                schema: "Billing");

            migrationBuilder.DropTable(
                name: "SubscriptionPrice",
                schema: "Billing");

            migrationBuilder.DropTable(
                name: "SubscriptionClaim",
                schema: "Billing");
        }
    }
}
