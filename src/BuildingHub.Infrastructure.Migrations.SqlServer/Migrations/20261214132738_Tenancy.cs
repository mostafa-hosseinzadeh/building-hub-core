using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildingHub.Infrastructure.Migrations.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class Tenancy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlInBatches(TenancySql.DropSingleIndexes);

            migrationBuilder.DropForeignKey(
                name: "FK_ApartmentAttributeValue_Apartment_ApartmentId",
                schema: "Building",
                table: "ApartmentAttributeValue");

            migrationBuilder.DropForeignKey(
                name: "FK_CoOwner_Person_PersonId",
                schema: "People",
                table: "CoOwner");

            migrationBuilder.DropForeignKey(
                name: "FK_CoOwner_Tenure_TenureId",
                schema: "People",
                table: "CoOwner");

            migrationBuilder.DropForeignKey(
                name: "FK_Headcount_Apartment_ApartmentId",
                schema: "People",
                table: "Headcount");

            migrationBuilder.DropForeignKey(
                name: "FK_Tenure_Apartment_ApartmentId",
                schema: "People",
                table: "Tenure");

            migrationBuilder.DropForeignKey(
                name: "FK_Tenure_Person_ContactPersonId",
                schema: "People",
                table: "Tenure");

            migrationBuilder.DropForeignKey(
                name: "FK_VacancyPeriod_Apartment_ApartmentId",
                schema: "People",
                table: "VacancyPeriod");

            migrationBuilder.DropIndex(
                name: "IX_VacancyPeriod_ApartmentId",
                schema: "People",
                table: "VacancyPeriod");

            migrationBuilder.DropIndex(
                name: "IX_Tenure_ApartmentId_Kind_FromDate",
                schema: "People",
                table: "Tenure");

            migrationBuilder.DropIndex(
                name: "IX_Tenure_ContactPersonId",
                schema: "People",
                table: "Tenure");

            migrationBuilder.DropIndex(
                name: "IX_RoleAssignment_UserId_Role_FromDate",
                schema: "Access",
                table: "RoleAssignment");

            migrationBuilder.DropIndex(
                name: "IX_Person_UserAccountId",
                schema: "People",
                table: "Person");

            migrationBuilder.DropIndex(
                name: "IX_Headcount_ApartmentId",
                schema: "People",
                table: "Headcount");

            migrationBuilder.DropIndex(
                name: "IX_CoOwner_PersonId",
                schema: "People",
                table: "CoOwner");

            migrationBuilder.DropIndex(
                name: "IX_CoOwner_TenureId_PersonId",
                schema: "People",
                table: "CoOwner");

            migrationBuilder.DropIndex(
                name: "IX_ApartmentAttributeValue_ApartmentId",
                schema: "Building",
                table: "ApartmentAttributeValue");

            migrationBuilder.DropIndex(
                name: "IX_Apartment_Number",
                schema: "Building",
                table: "Apartment");

            migrationBuilder.EnsureSchema(
                name: "Tenancy");

            migrationBuilder.AddColumn<long>(
                name: "TenantId",
                schema: "People",
                table: "VacancyPeriod",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "TenantId",
                schema: "People",
                table: "Tenure",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "TenantId",
                schema: "Access",
                table: "RoleAssignment",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "TenantId",
                schema: "People",
                table: "Person",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "TenantId",
                schema: "Access",
                table: "ManagementTerm",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "TenantId",
                schema: "People",
                table: "Headcount",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "TenantId",
                schema: "People",
                table: "CoOwner",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "TenantId",
                schema: "Building",
                table: "Building",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "TenantId",
                schema: "Audit",
                table: "AuditEvent",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "TenantId",
                schema: "Building",
                table: "ApartmentAttributeValue",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "TenantId",
                schema: "Building",
                table: "Apartment",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_VacancyPeriod_TenantId_Id",
                schema: "People",
                table: "VacancyPeriod",
                columns: new[] { "TenantId", "Id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Tenure_TenantId_Id",
                schema: "People",
                table: "Tenure",
                columns: new[] { "TenantId", "Id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Person_TenantId_Id",
                schema: "People",
                table: "Person",
                columns: new[] { "TenantId", "Id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_ManagementTerm_TenantId_Id",
                schema: "Access",
                table: "ManagementTerm",
                columns: new[] { "TenantId", "Id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Headcount_TenantId_Id",
                schema: "People",
                table: "Headcount",
                columns: new[] { "TenantId", "Id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_CoOwner_TenantId_Id",
                schema: "People",
                table: "CoOwner",
                columns: new[] { "TenantId", "Id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Building_TenantId_Id",
                schema: "Building",
                table: "Building",
                columns: new[] { "TenantId", "Id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_ApartmentAttributeValue_TenantId_Id",
                schema: "Building",
                table: "ApartmentAttributeValue",
                columns: new[] { "TenantId", "Id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Apartment_TenantId_Id",
                schema: "Building",
                table: "Apartment",
                columns: new[] { "TenantId", "Id" });

            migrationBuilder.CreateTable(
                name: "Tenant",
                schema: "Tenancy",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Route = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Tenant", x => x.Id);
                    table.CheckConstraint("CK_Tenant_Route", "\"Route\" COLLATE Latin1_General_100_BIN2 = LOWER(\"Route\")");
                    table.CheckConstraint("CK_Tenant_Status", "\"Status\" IN ('Active', 'Suspended', 'Archived')");
                });

            migrationBuilder.SqlInBatches(TenancySql.FirstTenant);

            migrationBuilder.CreateIndex(
                name: "IX_VacancyPeriod_TenantId_ApartmentId",
                schema: "People",
                table: "VacancyPeriod",
                columns: new[] { "TenantId", "ApartmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_Tenure_ApartmentId_Kind_FromDate",
                schema: "People",
                table: "Tenure",
                columns: new[] { "TenantId", "ApartmentId", "Kind", "FromDate" });

            migrationBuilder.CreateIndex(
                name: "IX_Tenure_TenantId_ContactPersonId",
                schema: "People",
                table: "Tenure",
                columns: new[] { "TenantId", "ContactPersonId" });

            migrationBuilder.CreateIndex(
                name: "IX_RoleAssignment_TenantId_UserId_Role_FromDate",
                schema: "Access",
                table: "RoleAssignment",
                columns: new[] { "TenantId", "UserId", "Role", "FromDate" });

            migrationBuilder.CreateIndex(
                name: "IX_RoleAssignment_UserId",
                schema: "Access",
                table: "RoleAssignment",
                column: "UserId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_RoleAssignment_Tenant",
                schema: "Access",
                table: "RoleAssignment",
                sql: "(\"Role\" = 'Administrator' AND \"TenantId\" IS NULL) OR (\"Role\" <> 'Administrator' AND \"TenantId\" IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_Person_UserAccountId",
                schema: "People",
                table: "Person",
                columns: new[] { "TenantId", "UserAccountId" },
                unique: true,
                filter: "[UserAccountId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Person_UserAccountId1",
                schema: "People",
                table: "Person",
                column: "UserAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_ManagementTerm_Open",
                schema: "Access",
                table: "ManagementTerm",
                column: "TenantId",
                unique: true,
                filter: "\"EndedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Headcount_TenantId_ApartmentId",
                schema: "People",
                table: "Headcount",
                columns: new[] { "TenantId", "ApartmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_CoOwner_TenantId_PersonId",
                schema: "People",
                table: "CoOwner",
                columns: new[] { "TenantId", "PersonId" });

            migrationBuilder.CreateIndex(
                name: "IX_CoOwner_TenureId_PersonId",
                schema: "People",
                table: "CoOwner",
                columns: new[] { "TenantId", "TenureId", "PersonId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Building_Single",
                schema: "Building",
                table: "Building",
                column: "TenantId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AuditEvent_TenantId_Id",
                schema: "Audit",
                table: "AuditEvent",
                columns: new[] { "TenantId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_ApartmentAttributeValue_TenantId_ApartmentId",
                schema: "Building",
                table: "ApartmentAttributeValue",
                columns: new[] { "TenantId", "ApartmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_Apartment_Number",
                schema: "Building",
                table: "Apartment",
                columns: new[] { "TenantId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Tenant_Route",
                schema: "Tenancy",
                table: "Tenant",
                column: "Route",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Apartment_Tenant_TenantId",
                schema: "Building",
                table: "Apartment",
                column: "TenantId",
                principalSchema: "Tenancy",
                principalTable: "Tenant",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ApartmentAttributeValue_Apartment_TenantId_ApartmentId",
                schema: "Building",
                table: "ApartmentAttributeValue",
                columns: new[] { "TenantId", "ApartmentId" },
                principalSchema: "Building",
                principalTable: "Apartment",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ApartmentAttributeValue_Tenant_TenantId",
                schema: "Building",
                table: "ApartmentAttributeValue",
                column: "TenantId",
                principalSchema: "Tenancy",
                principalTable: "Tenant",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Building_Tenant_TenantId",
                schema: "Building",
                table: "Building",
                column: "TenantId",
                principalSchema: "Tenancy",
                principalTable: "Tenant",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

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
                name: "FK_CoOwner_Tenant_TenantId",
                schema: "People",
                table: "CoOwner",
                column: "TenantId",
                principalSchema: "Tenancy",
                principalTable: "Tenant",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_CoOwner_Tenure_TenantId_TenureId",
                schema: "People",
                table: "CoOwner",
                columns: new[] { "TenantId", "TenureId" },
                principalSchema: "People",
                principalTable: "Tenure",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Headcount_Apartment_TenantId_ApartmentId",
                schema: "People",
                table: "Headcount",
                columns: new[] { "TenantId", "ApartmentId" },
                principalSchema: "Building",
                principalTable: "Apartment",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Headcount_Tenant_TenantId",
                schema: "People",
                table: "Headcount",
                column: "TenantId",
                principalSchema: "Tenancy",
                principalTable: "Tenant",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ManagementTerm_Tenant_TenantId",
                schema: "Access",
                table: "ManagementTerm",
                column: "TenantId",
                principalSchema: "Tenancy",
                principalTable: "Tenant",
                principalColumn: "Id",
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
                name: "FK_RoleAssignment_Tenant_TenantId",
                schema: "Access",
                table: "RoleAssignment",
                column: "TenantId",
                principalSchema: "Tenancy",
                principalTable: "Tenant",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Tenure_Apartment_TenantId_ApartmentId",
                schema: "People",
                table: "Tenure",
                columns: new[] { "TenantId", "ApartmentId" },
                principalSchema: "Building",
                principalTable: "Apartment",
                principalColumns: new[] { "TenantId", "Id" },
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

            migrationBuilder.AddForeignKey(
                name: "FK_Tenure_Tenant_TenantId",
                schema: "People",
                table: "Tenure",
                column: "TenantId",
                principalSchema: "Tenancy",
                principalTable: "Tenant",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_VacancyPeriod_Apartment_TenantId_ApartmentId",
                schema: "People",
                table: "VacancyPeriod",
                columns: new[] { "TenantId", "ApartmentId" },
                principalSchema: "Building",
                principalTable: "Apartment",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_VacancyPeriod_Tenant_TenantId",
                schema: "People",
                table: "VacancyPeriod",
                column: "TenantId",
                principalSchema: "Tenancy",
                principalTable: "Tenant",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.SqlInBatches(TenancySql.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlInBatches(TenancySql.Down);

            migrationBuilder.DropForeignKey(
                name: "FK_Apartment_Tenant_TenantId",
                schema: "Building",
                table: "Apartment");

            migrationBuilder.DropForeignKey(
                name: "FK_ApartmentAttributeValue_Apartment_TenantId_ApartmentId",
                schema: "Building",
                table: "ApartmentAttributeValue");

            migrationBuilder.DropForeignKey(
                name: "FK_ApartmentAttributeValue_Tenant_TenantId",
                schema: "Building",
                table: "ApartmentAttributeValue");

            migrationBuilder.DropForeignKey(
                name: "FK_Building_Tenant_TenantId",
                schema: "Building",
                table: "Building");

            migrationBuilder.DropForeignKey(
                name: "FK_CoOwner_Person_TenantId_PersonId",
                schema: "People",
                table: "CoOwner");

            migrationBuilder.DropForeignKey(
                name: "FK_CoOwner_Tenant_TenantId",
                schema: "People",
                table: "CoOwner");

            migrationBuilder.DropForeignKey(
                name: "FK_CoOwner_Tenure_TenantId_TenureId",
                schema: "People",
                table: "CoOwner");

            migrationBuilder.DropForeignKey(
                name: "FK_Headcount_Apartment_TenantId_ApartmentId",
                schema: "People",
                table: "Headcount");

            migrationBuilder.DropForeignKey(
                name: "FK_Headcount_Tenant_TenantId",
                schema: "People",
                table: "Headcount");

            migrationBuilder.DropForeignKey(
                name: "FK_ManagementTerm_Tenant_TenantId",
                schema: "Access",
                table: "ManagementTerm");

            migrationBuilder.DropForeignKey(
                name: "FK_Person_Tenant_TenantId",
                schema: "People",
                table: "Person");

            migrationBuilder.DropForeignKey(
                name: "FK_RoleAssignment_Tenant_TenantId",
                schema: "Access",
                table: "RoleAssignment");

            migrationBuilder.DropForeignKey(
                name: "FK_Tenure_Apartment_TenantId_ApartmentId",
                schema: "People",
                table: "Tenure");

            migrationBuilder.DropForeignKey(
                name: "FK_Tenure_Person_TenantId_ContactPersonId",
                schema: "People",
                table: "Tenure");

            migrationBuilder.DropForeignKey(
                name: "FK_Tenure_Tenant_TenantId",
                schema: "People",
                table: "Tenure");

            migrationBuilder.DropForeignKey(
                name: "FK_VacancyPeriod_Apartment_TenantId_ApartmentId",
                schema: "People",
                table: "VacancyPeriod");

            migrationBuilder.DropForeignKey(
                name: "FK_VacancyPeriod_Tenant_TenantId",
                schema: "People",
                table: "VacancyPeriod");

            migrationBuilder.DropTable(
                name: "Tenant",
                schema: "Tenancy");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_VacancyPeriod_TenantId_Id",
                schema: "People",
                table: "VacancyPeriod");

            migrationBuilder.DropIndex(
                name: "IX_VacancyPeriod_TenantId_ApartmentId",
                schema: "People",
                table: "VacancyPeriod");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Tenure_TenantId_Id",
                schema: "People",
                table: "Tenure");

            migrationBuilder.DropIndex(
                name: "IX_Tenure_ApartmentId_Kind_FromDate",
                schema: "People",
                table: "Tenure");

            migrationBuilder.DropIndex(
                name: "IX_Tenure_TenantId_ContactPersonId",
                schema: "People",
                table: "Tenure");

            migrationBuilder.DropIndex(
                name: "IX_RoleAssignment_TenantId_UserId_Role_FromDate",
                schema: "Access",
                table: "RoleAssignment");

            migrationBuilder.DropIndex(
                name: "IX_RoleAssignment_UserId",
                schema: "Access",
                table: "RoleAssignment");

            migrationBuilder.DropCheckConstraint(
                name: "CK_RoleAssignment_Tenant",
                schema: "Access",
                table: "RoleAssignment");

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

            migrationBuilder.DropUniqueConstraint(
                name: "AK_ManagementTerm_TenantId_Id",
                schema: "Access",
                table: "ManagementTerm");

            migrationBuilder.DropIndex(
                name: "IX_ManagementTerm_Open",
                schema: "Access",
                table: "ManagementTerm");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Headcount_TenantId_Id",
                schema: "People",
                table: "Headcount");

            migrationBuilder.DropIndex(
                name: "IX_Headcount_TenantId_ApartmentId",
                schema: "People",
                table: "Headcount");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_CoOwner_TenantId_Id",
                schema: "People",
                table: "CoOwner");

            migrationBuilder.DropIndex(
                name: "IX_CoOwner_TenantId_PersonId",
                schema: "People",
                table: "CoOwner");

            migrationBuilder.DropIndex(
                name: "IX_CoOwner_TenureId_PersonId",
                schema: "People",
                table: "CoOwner");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Building_TenantId_Id",
                schema: "Building",
                table: "Building");

            migrationBuilder.DropIndex(
                name: "IX_Building_Single",
                schema: "Building",
                table: "Building");

            migrationBuilder.DropIndex(
                name: "IX_AuditEvent_TenantId_Id",
                schema: "Audit",
                table: "AuditEvent");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_ApartmentAttributeValue_TenantId_Id",
                schema: "Building",
                table: "ApartmentAttributeValue");

            migrationBuilder.DropIndex(
                name: "IX_ApartmentAttributeValue_TenantId_ApartmentId",
                schema: "Building",
                table: "ApartmentAttributeValue");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Apartment_TenantId_Id",
                schema: "Building",
                table: "Apartment");

            migrationBuilder.DropIndex(
                name: "IX_Apartment_Number",
                schema: "Building",
                table: "Apartment");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "People",
                table: "VacancyPeriod");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "People",
                table: "Tenure");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "Access",
                table: "RoleAssignment");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "People",
                table: "Person");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "Access",
                table: "ManagementTerm");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "People",
                table: "Headcount");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "People",
                table: "CoOwner");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "Building",
                table: "Building");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "Audit",
                table: "AuditEvent");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "Building",
                table: "ApartmentAttributeValue");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "Building",
                table: "Apartment");

            migrationBuilder.CreateIndex(
                name: "IX_VacancyPeriod_ApartmentId",
                schema: "People",
                table: "VacancyPeriod",
                column: "ApartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_Tenure_ApartmentId_Kind_FromDate",
                schema: "People",
                table: "Tenure",
                columns: new[] { "ApartmentId", "Kind", "FromDate" });

            migrationBuilder.CreateIndex(
                name: "IX_Tenure_ContactPersonId",
                schema: "People",
                table: "Tenure",
                column: "ContactPersonId");

            migrationBuilder.CreateIndex(
                name: "IX_RoleAssignment_UserId_Role_FromDate",
                schema: "Access",
                table: "RoleAssignment",
                columns: new[] { "UserId", "Role", "FromDate" });

            migrationBuilder.CreateIndex(
                name: "IX_Person_UserAccountId",
                schema: "People",
                table: "Person",
                column: "UserAccountId",
                unique: true,
                filter: "[UserAccountId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Headcount_ApartmentId",
                schema: "People",
                table: "Headcount",
                column: "ApartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_CoOwner_PersonId",
                schema: "People",
                table: "CoOwner",
                column: "PersonId");

            migrationBuilder.CreateIndex(
                name: "IX_CoOwner_TenureId_PersonId",
                schema: "People",
                table: "CoOwner",
                columns: new[] { "TenureId", "PersonId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ApartmentAttributeValue_ApartmentId",
                schema: "Building",
                table: "ApartmentAttributeValue",
                column: "ApartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_Apartment_Number",
                schema: "Building",
                table: "Apartment",
                column: "Number",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_ApartmentAttributeValue_Apartment_ApartmentId",
                schema: "Building",
                table: "ApartmentAttributeValue",
                column: "ApartmentId",
                principalSchema: "Building",
                principalTable: "Apartment",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_CoOwner_Person_PersonId",
                schema: "People",
                table: "CoOwner",
                column: "PersonId",
                principalSchema: "People",
                principalTable: "Person",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_CoOwner_Tenure_TenureId",
                schema: "People",
                table: "CoOwner",
                column: "TenureId",
                principalSchema: "People",
                principalTable: "Tenure",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Headcount_Apartment_ApartmentId",
                schema: "People",
                table: "Headcount",
                column: "ApartmentId",
                principalSchema: "Building",
                principalTable: "Apartment",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Tenure_Apartment_ApartmentId",
                schema: "People",
                table: "Tenure",
                column: "ApartmentId",
                principalSchema: "Building",
                principalTable: "Apartment",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Tenure_Person_ContactPersonId",
                schema: "People",
                table: "Tenure",
                column: "ContactPersonId",
                principalSchema: "People",
                principalTable: "Person",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_VacancyPeriod_Apartment_ApartmentId",
                schema: "People",
                table: "VacancyPeriod",
                column: "ApartmentId",
                principalSchema: "Building",
                principalTable: "Apartment",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.SqlInBatches(TenancySql.RestoreSingleIndexes);
        }
    }
}
