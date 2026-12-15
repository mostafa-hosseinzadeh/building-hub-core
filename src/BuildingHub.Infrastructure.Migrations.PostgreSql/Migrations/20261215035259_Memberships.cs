using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace BuildingHub.Infrastructure.Migrations.PostgreSql.Migrations
{
    /// <inheritdoc />
    public partial class Memberships : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Verified persons made before this step read as verified in the messenger, the only way step T.3 foresaw.
            migrationBuilder.Sql(MembershipsSql.RemoveObsoleteRows);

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

            migrationBuilder.DropCheckConstraint(
                name: "CK_BuildingParty_Kind",
                schema: "People",
                table: "BuildingParty");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AccessCode_Purpose",
                schema: "Access",
                table: "AccessCode");

            migrationBuilder.AlterColumn<long>(
                name: "UserId",
                schema: "Access",
                table: "RoleAssignment",
                type: "bigint",
                nullable: true,
                oldClrType: typeof(long),
                oldType: "bigint");

            migrationBuilder.AddColumn<long>(
                name: "PartyId",
                schema: "Access",
                table: "RoleAssignment",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Method",
                schema: "Identity",
                table: "Person",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "Messenger");

            migrationBuilder.AddColumn<long>(
                name: "PendingPersonId",
                schema: "People",
                table: "BuildingParty",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Membership",
                schema: "Tenancy",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    Status = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Membership", x => x.Id);
                    table.UniqueConstraint("AK_Membership_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_Membership_Status", "\"Status\" IN ('Invited', 'Active', 'Declined', 'Removed')");
                    table.ForeignKey(
                        name: "FK_Membership_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Membership_UserAccount_UserId",
                        column: x => x.UserId,
                        principalSchema: "Access",
                        principalTable: "UserAccount",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RoleAssignment_PartyId_Role_FromDate",
                schema: "Access",
                table: "RoleAssignment",
                columns: new[] { "TenantId", "PartyId", "Role", "FromDate" });

            migrationBuilder.CreateIndex(
                name: "IX_RoleAssignment_UserId_Role_FromDate",
                schema: "Access",
                table: "RoleAssignment",
                columns: new[] { "UserId", "Role", "FromDate" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_RoleAssignment_Tenant",
                schema: "Access",
                table: "RoleAssignment",
                sql: "(\"Role\" = 'Administrator' AND \"TenantId\" IS NULL AND \"UserId\" IS NOT NULL AND \"PartyId\" IS NULL) OR (\"Role\" <> 'Administrator' AND \"TenantId\" IS NOT NULL AND \"PartyId\" IS NOT NULL AND \"UserId\" IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Person_Method",
                schema: "Identity",
                table: "Person",
                sql: "\"Method\" IN ('Messenger', 'Manual')");

            migrationBuilder.CreateIndex(
                name: "IX_BuildingParty_PendingPersonId",
                schema: "People",
                table: "BuildingParty",
                columns: new[] { "TenantId", "PendingPersonId" },
                unique: true,
                filter: "\"PendingPersonId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_BuildingParty_PendingPersonId1",
                schema: "People",
                table: "BuildingParty",
                column: "PendingPersonId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_BuildingParty_Kind",
                schema: "People",
                table: "BuildingParty",
                sql: "(\"Kind\" = 'Real' AND \"FirstName\" IS NOT NULL AND \"LastName\" IS NOT NULL AND \"LegalName\" IS NULL) OR (\"Kind\" = 'Legal' AND \"LegalName\" IS NOT NULL AND \"FirstName\" IS NULL AND \"LastName\" IS NULL AND \"PersonId\" IS NULL AND \"PendingPersonId\" IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AccessCode_Purpose",
                schema: "Access",
                table: "AccessCode",
                sql: "\"Purpose\" IN ('PasswordReset')");

            migrationBuilder.CreateIndex(
                name: "IX_Membership_AccountId",
                schema: "Tenancy",
                table: "Membership",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_Membership_UserId",
                schema: "Tenancy",
                table: "Membership",
                columns: new[] { "TenantId", "UserId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_BuildingParty_Person_PendingPersonId",
                schema: "People",
                table: "BuildingParty",
                column: "PendingPersonId",
                principalSchema: "Identity",
                principalTable: "Person",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_RoleAssignment_BuildingParty_TenantId_PartyId",
                schema: "Access",
                table: "RoleAssignment",
                columns: new[] { "TenantId", "PartyId" },
                principalSchema: "People",
                principalTable: "BuildingParty",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql(MembershipsSql.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(MembershipsSql.Down);

            migrationBuilder.DropForeignKey(
                name: "FK_BuildingParty_Person_PendingPersonId",
                schema: "People",
                table: "BuildingParty");

            migrationBuilder.DropForeignKey(
                name: "FK_RoleAssignment_BuildingParty_TenantId_PartyId",
                schema: "Access",
                table: "RoleAssignment");

            migrationBuilder.DropTable(
                name: "Membership",
                schema: "Tenancy");

            migrationBuilder.DropIndex(
                name: "IX_RoleAssignment_PartyId_Role_FromDate",
                schema: "Access",
                table: "RoleAssignment");

            migrationBuilder.DropIndex(
                name: "IX_RoleAssignment_UserId_Role_FromDate",
                schema: "Access",
                table: "RoleAssignment");

            migrationBuilder.DropCheckConstraint(
                name: "CK_RoleAssignment_Tenant",
                schema: "Access",
                table: "RoleAssignment");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Person_Method",
                schema: "Identity",
                table: "Person");

            migrationBuilder.DropIndex(
                name: "IX_BuildingParty_PendingPersonId",
                schema: "People",
                table: "BuildingParty");

            migrationBuilder.DropIndex(
                name: "IX_BuildingParty_PendingPersonId1",
                schema: "People",
                table: "BuildingParty");

            migrationBuilder.DropCheckConstraint(
                name: "CK_BuildingParty_Kind",
                schema: "People",
                table: "BuildingParty");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AccessCode_Purpose",
                schema: "Access",
                table: "AccessCode");

            migrationBuilder.DropColumn(
                name: "PartyId",
                schema: "Access",
                table: "RoleAssignment");

            migrationBuilder.DropColumn(
                name: "Method",
                schema: "Identity",
                table: "Person");

            migrationBuilder.DropColumn(
                name: "PendingPersonId",
                schema: "People",
                table: "BuildingParty");

            migrationBuilder.AlterColumn<long>(
                name: "UserId",
                schema: "Access",
                table: "RoleAssignment",
                type: "bigint",
                nullable: false,
                defaultValue: 0L,
                oldClrType: typeof(long),
                oldType: "bigint",
                oldNullable: true);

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

            migrationBuilder.AddCheckConstraint(
                name: "CK_BuildingParty_Kind",
                schema: "People",
                table: "BuildingParty",
                sql: "(\"Kind\" = 'Real' AND \"FirstName\" IS NOT NULL AND \"LastName\" IS NOT NULL AND \"LegalName\" IS NULL) OR (\"Kind\" = 'Legal' AND \"LegalName\" IS NOT NULL AND \"FirstName\" IS NULL AND \"LastName\" IS NULL AND \"PersonId\" IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AccessCode_Purpose",
                schema: "Access",
                table: "AccessCode",
                sql: "\"Purpose\" IN ('Invitation', 'PasswordReset')");
        }
    }
}
