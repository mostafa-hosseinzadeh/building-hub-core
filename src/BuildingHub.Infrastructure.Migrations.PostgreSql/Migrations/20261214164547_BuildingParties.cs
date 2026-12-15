using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace BuildingHub.Infrastructure.Migrations.PostgreSql.Migrations
{
    /// <inheritdoc />
    public partial class BuildingParties : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // M1 people are not converted to building records (no data migration before release 1.0, owner's decision
            // 2026-12-14; ADR 0021): their tenures and co-owners go with them, and the emptied table becomes
            // "Identity"."Person".
            migrationBuilder.Sql("""DELETE FROM "People"."CoOwner"; DELETE FROM "People"."Tenure"; DELETE FROM "People"."Person";""");

            migrationBuilder.DropForeignKey(
                name: "FK_CoOwner_Person_TenantId_PersonId",
                schema: "People",
                table: "CoOwner");

            migrationBuilder.DropForeignKey(
                name: "FK_Person_Tenant_TenantId",
                schema: "People",
                table: "Person");

            migrationBuilder.DropForeignKey(
                name: "FK_Tenure_Person_TenantId_ContactPersonId",
                schema: "People",
                table: "Tenure");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Tenure_Contact",
                schema: "People",
                table: "Tenure");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Person_TenantId_Id",
                schema: "People",
                table: "Person");

            migrationBuilder.DropIndex(
                name: "IX_Person_UserAccountId",
                schema: "People",
                table: "Person");

            migrationBuilder.DropIndex(
                name: "IX_Person_UserAccountId1",
                schema: "People",
                table: "Person");

            migrationBuilder.DropColumn(
                name: "Email",
                schema: "People",
                table: "Person");

            migrationBuilder.DropColumn(
                name: "Phone",
                schema: "People",
                table: "Person");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "People",
                table: "Person");

            migrationBuilder.EnsureSchema(
                name: "Identity");

            migrationBuilder.RenameTable(
                name: "Person",
                schema: "People",
                newName: "Person",
                newSchema: "Identity");

            migrationBuilder.RenameColumn(
                name: "ContactPersonId",
                schema: "People",
                table: "Tenure",
                newName: "ContactPartyId");

            migrationBuilder.RenameIndex(
                name: "IX_Tenure_TenantId_ContactPersonId",
                schema: "People",
                table: "Tenure",
                newName: "IX_Tenure_TenantId_ContactPartyId");

            migrationBuilder.RenameColumn(
                name: "PersonId",
                schema: "People",
                table: "CoOwner",
                newName: "PartyId");

            migrationBuilder.RenameIndex(
                name: "IX_CoOwner_TenantId_PersonId",
                schema: "People",
                table: "CoOwner",
                newName: "IX_CoOwner_TenantId_PartyId");

            migrationBuilder.RenameColumn(
                name: "DisplayName",
                schema: "Identity",
                table: "Person",
                newName: "LastName");

            migrationBuilder.AddColumn<string>(
                name: "FirstName",
                schema: "Identity",
                table: "Person",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Mobile",
                schema: "Identity",
                table: "Person",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "NationalCode",
                schema: "Identity",
                table: "Person",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "VerifiedAt",
                schema: "Identity",
                table: "Person",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.CreateTable(
                name: "BuildingParty",
                schema: "People",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    Kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    FirstName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    LastName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    LegalName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    DisplayName = table.Column<string>(type: "character varying(101)", maxLength: 101, nullable: false),
                    Mobile = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    NationalCode = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: true),
                    Email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                    PersonId = table.Column<long>(type: "bigint", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BuildingParty", x => x.Id);
                    table.UniqueConstraint("AK_BuildingParty_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_BuildingParty_Kind", "(\"Kind\" = 'Real' AND \"FirstName\" IS NOT NULL AND \"LastName\" IS NOT NULL AND \"LegalName\" IS NULL) OR (\"Kind\" = 'Legal' AND \"LegalName\" IS NOT NULL AND \"FirstName\" IS NULL AND \"LastName\" IS NULL AND \"PersonId\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_BuildingParty_Person_PersonId",
                        column: x => x.PersonId,
                        principalSchema: "Identity",
                        principalTable: "Person",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BuildingParty_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MobileLookupDay",
                schema: "Identity",
                columns: table => new
                {
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    Day = table.Column<DateOnly>(type: "date", nullable: false),
                    Count = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MobileLookupDay", x => new { x.UserId, x.Day });
                    table.CheckConstraint("CK_MobileLookupDay_Count", "\"Count\" >= 0");
                    table.ForeignKey(
                        name: "FK_MobileLookupDay_UserAccount_UserId",
                        column: x => x.UserId,
                        principalSchema: "Access",
                        principalTable: "UserAccount",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Tenure_Contact",
                schema: "People",
                table: "Tenure",
                sql: "\"Kind\" = 'Residency' OR \"ContactPartyId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Person_Mobile",
                schema: "Identity",
                table: "Person",
                column: "Mobile",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Person_NationalCode",
                schema: "Identity",
                table: "Person",
                column: "NationalCode",
                unique: true,
                filter: "\"NationalCode\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Person_UserAccountId",
                schema: "Identity",
                table: "Person",
                column: "UserAccountId",
                unique: true,
                filter: "\"UserAccountId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_BuildingParty_Mobile",
                schema: "People",
                table: "BuildingParty",
                columns: new[] { "TenantId", "Mobile" });

            migrationBuilder.CreateIndex(
                name: "IX_BuildingParty_NationalCode",
                schema: "People",
                table: "BuildingParty",
                columns: new[] { "TenantId", "NationalCode" });

            migrationBuilder.CreateIndex(
                name: "IX_BuildingParty_PersonId",
                schema: "People",
                table: "BuildingParty",
                columns: new[] { "TenantId", "PersonId" },
                unique: true,
                filter: "\"PersonId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_BuildingParty_PersonId1",
                schema: "People",
                table: "BuildingParty",
                column: "PersonId");

            migrationBuilder.AddForeignKey(
                name: "FK_CoOwner_BuildingParty_TenantId_PartyId",
                schema: "People",
                table: "CoOwner",
                columns: new[] { "TenantId", "PartyId" },
                principalSchema: "People",
                principalTable: "BuildingParty",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Tenure_BuildingParty_TenantId_ContactPartyId",
                schema: "People",
                table: "Tenure",
                columns: new[] { "TenantId", "ContactPartyId" },
                principalSchema: "People",
                principalTable: "BuildingParty",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CoOwner_BuildingParty_TenantId_PartyId",
                schema: "People",
                table: "CoOwner");

            migrationBuilder.DropForeignKey(
                name: "FK_Tenure_BuildingParty_TenantId_ContactPartyId",
                schema: "People",
                table: "Tenure");

            migrationBuilder.DropTable(
                name: "BuildingParty",
                schema: "People");

            migrationBuilder.DropTable(
                name: "MobileLookupDay",
                schema: "Identity");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Tenure_Contact",
                schema: "People",
                table: "Tenure");

            migrationBuilder.DropIndex(
                name: "IX_Person_Mobile",
                schema: "Identity",
                table: "Person");

            migrationBuilder.DropIndex(
                name: "IX_Person_NationalCode",
                schema: "Identity",
                table: "Person");

            migrationBuilder.DropIndex(
                name: "IX_Person_UserAccountId",
                schema: "Identity",
                table: "Person");

            migrationBuilder.DropColumn(
                name: "FirstName",
                schema: "Identity",
                table: "Person");

            migrationBuilder.DropColumn(
                name: "Mobile",
                schema: "Identity",
                table: "Person");

            migrationBuilder.DropColumn(
                name: "NationalCode",
                schema: "Identity",
                table: "Person");

            migrationBuilder.DropColumn(
                name: "VerifiedAt",
                schema: "Identity",
                table: "Person");

            migrationBuilder.RenameTable(
                name: "Person",
                schema: "Identity",
                newName: "Person",
                newSchema: "People");

            migrationBuilder.RenameColumn(
                name: "ContactPartyId",
                schema: "People",
                table: "Tenure",
                newName: "ContactPersonId");

            migrationBuilder.RenameIndex(
                name: "IX_Tenure_TenantId_ContactPartyId",
                schema: "People",
                table: "Tenure",
                newName: "IX_Tenure_TenantId_ContactPersonId");

            migrationBuilder.RenameColumn(
                name: "PartyId",
                schema: "People",
                table: "CoOwner",
                newName: "PersonId");

            migrationBuilder.RenameIndex(
                name: "IX_CoOwner_TenantId_PartyId",
                schema: "People",
                table: "CoOwner",
                newName: "IX_CoOwner_TenantId_PersonId");

            migrationBuilder.RenameColumn(
                name: "LastName",
                schema: "People",
                table: "Person",
                newName: "DisplayName");

            migrationBuilder.AddColumn<string>(
                name: "Email",
                schema: "People",
                table: "Person",
                type: "character varying(254)",
                maxLength: 254,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Phone",
                schema: "People",
                table: "Person",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "TenantId",
                schema: "People",
                table: "Person",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Person_TenantId_Id",
                schema: "People",
                table: "Person",
                columns: new[] { "TenantId", "Id" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Tenure_Contact",
                schema: "People",
                table: "Tenure",
                sql: "\"Kind\" = 'Residency' OR \"ContactPersonId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Person_UserAccountId",
                schema: "People",
                table: "Person",
                columns: new[] { "TenantId", "UserAccountId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Person_UserAccountId1",
                schema: "People",
                table: "Person",
                column: "UserAccountId");

            migrationBuilder.AddForeignKey(
                name: "FK_CoOwner_Person_TenantId_PersonId",
                schema: "People",
                table: "CoOwner",
                columns: new[] { "TenantId", "PersonId" },
                principalSchema: "People",
                principalTable: "Person",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Person_Tenant_TenantId",
                schema: "People",
                table: "Person",
                column: "TenantId",
                principalSchema: "Tenancy",
                principalTable: "Tenant",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Tenure_Person_TenantId_ContactPersonId",
                schema: "People",
                table: "Tenure",
                columns: new[] { "TenantId", "ContactPersonId" },
                principalSchema: "People",
                principalTable: "Person",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);
        }
    }
}
