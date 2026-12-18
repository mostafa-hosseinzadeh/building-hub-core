using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace BuildingHub.Infrastructure.Migrations.PostgreSql.Migrations
{
    /// <inheritdoc />
    public partial class BotTotpBuildingsMerge : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_OneTimeLink_Purpose",
                schema: "Access",
                table: "OneTimeLink");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Conversation_Step",
                schema: "Messaging",
                table: "Conversation");

            migrationBuilder.AddColumn<int>(
                name: "MaxBuildings",
                schema: "Access",
                table: "UserAccount",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "MergedIntoId",
                schema: "Access",
                table: "UserAccount",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MaxBuildingsPerUser",
                schema: "System",
                table: "PlatformSettings",
                type: "integer",
                nullable: false,
                defaultValue: 3);

            migrationBuilder.AddColumn<long>(
                name: "MergedIntoId",
                schema: "Identity",
                table: "Person",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PersonMerge",
                schema: "Identity",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    KeptPersonId = table.Column<long>(type: "bigint", nullable: false),
                    MergedPersonId = table.Column<long>(type: "bigint", nullable: false),
                    RequestedByUserId = table.Column<long>(type: "bigint", nullable: false),
                    RequestedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DecidedByUserId = table.Column<long>(type: "bigint", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PersonMerge", x => x.Id);
                    table.CheckConstraint("CK_PersonMerge_Persons", "\"KeptPersonId\" <> \"MergedPersonId\"");
                    table.CheckConstraint("CK_PersonMerge_Status", "\"Status\" IN ('Pending', 'Approved', 'Refused')");
                    table.ForeignKey(
                        name: "FK_PersonMerge_Person_KeptPersonId",
                        column: x => x.KeptPersonId,
                        principalSchema: "Identity",
                        principalTable: "Person",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PersonMerge_Person_MergedPersonId",
                        column: x => x.MergedPersonId,
                        principalSchema: "Identity",
                        principalTable: "Person",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PersonMerge_UserAccount_DecidedByUserId",
                        column: x => x.DecidedByUserId,
                        principalSchema: "Access",
                        principalTable: "UserAccount",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PersonMerge_UserAccount_RequestedByUserId",
                        column: x => x.RequestedByUserId,
                        principalSchema: "Access",
                        principalTable: "UserAccount",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_UserAccount_MergedIntoId",
                schema: "Access",
                table: "UserAccount",
                column: "MergedIntoId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_UserAccount_MaxBuildings",
                schema: "Access",
                table: "UserAccount",
                sql: "\"MaxBuildings\" IS NULL OR \"MaxBuildings\" BETWEEN 0 AND 1000");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PlatformSettings_MaxBuildingsPerUser",
                schema: "System",
                table: "PlatformSettings",
                sql: "\"MaxBuildingsPerUser\" BETWEEN 0 AND 1000");

            migrationBuilder.CreateIndex(
                name: "IX_Person_MergedIntoId",
                schema: "Identity",
                table: "Person",
                column: "MergedIntoId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Person_MergedIntoId",
                schema: "Identity",
                table: "Person",
                sql: "\"MergedIntoId\" IS NULL OR \"Mobile\" IS NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_OneTimeLink_Purpose",
                schema: "Access",
                table: "OneTimeLink",
                sql: "\"Purpose\" IN ('SignIn', 'PasswordReset', 'Connect', 'Merge')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Conversation_Step",
                schema: "Messaging",
                table: "Conversation",
                sql: "\"Step\" IN ('Idle', 'AwaitingFirstName', 'AwaitingLastName', 'AwaitingTotp', 'AwaitingMergeConfirmation')");

            migrationBuilder.CreateIndex(
                name: "IX_PersonMerge_DecidedByUserId",
                schema: "Identity",
                table: "PersonMerge",
                column: "DecidedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_PersonMerge_MergedPersonId",
                schema: "Identity",
                table: "PersonMerge",
                column: "MergedPersonId");

            migrationBuilder.CreateIndex(
                name: "IX_PersonMerge_Pending",
                schema: "Identity",
                table: "PersonMerge",
                columns: new[] { "KeptPersonId", "MergedPersonId" },
                unique: true,
                filter: "\"Status\" = 'Pending'");

            migrationBuilder.CreateIndex(
                name: "IX_PersonMerge_RequestedAt",
                schema: "Identity",
                table: "PersonMerge",
                column: "RequestedAt");

            migrationBuilder.CreateIndex(
                name: "IX_PersonMerge_RequestedByUserId",
                schema: "Identity",
                table: "PersonMerge",
                column: "RequestedByUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_Person_Person_MergedIntoId",
                schema: "Identity",
                table: "Person",
                column: "MergedIntoId",
                principalSchema: "Identity",
                principalTable: "Person",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_UserAccount_UserAccount_MergedIntoId",
                schema: "Access",
                table: "UserAccount",
                column: "MergedIntoId",
                principalSchema: "Access",
                principalTable: "UserAccount",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Person_Person_MergedIntoId",
                schema: "Identity",
                table: "Person");

            migrationBuilder.DropForeignKey(
                name: "FK_UserAccount_UserAccount_MergedIntoId",
                schema: "Access",
                table: "UserAccount");

            migrationBuilder.DropTable(
                name: "PersonMerge",
                schema: "Identity");

            migrationBuilder.DropIndex(
                name: "IX_UserAccount_MergedIntoId",
                schema: "Access",
                table: "UserAccount");

            migrationBuilder.DropCheckConstraint(
                name: "CK_UserAccount_MaxBuildings",
                schema: "Access",
                table: "UserAccount");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PlatformSettings_MaxBuildingsPerUser",
                schema: "System",
                table: "PlatformSettings");

            migrationBuilder.DropIndex(
                name: "IX_Person_MergedIntoId",
                schema: "Identity",
                table: "Person");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Person_MergedIntoId",
                schema: "Identity",
                table: "Person");

            migrationBuilder.DropCheckConstraint(
                name: "CK_OneTimeLink_Purpose",
                schema: "Access",
                table: "OneTimeLink");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Conversation_Step",
                schema: "Messaging",
                table: "Conversation");

            migrationBuilder.DropColumn(
                name: "MaxBuildings",
                schema: "Access",
                table: "UserAccount");

            migrationBuilder.DropColumn(
                name: "MergedIntoId",
                schema: "Access",
                table: "UserAccount");

            migrationBuilder.DropColumn(
                name: "MaxBuildingsPerUser",
                schema: "System",
                table: "PlatformSettings");

            migrationBuilder.DropColumn(
                name: "MergedIntoId",
                schema: "Identity",
                table: "Person");

            migrationBuilder.AddCheckConstraint(
                name: "CK_OneTimeLink_Purpose",
                schema: "Access",
                table: "OneTimeLink",
                sql: "\"Purpose\" IN ('SignIn', 'PasswordReset', 'Connect')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Conversation_Step",
                schema: "Messaging",
                table: "Conversation",
                sql: "\"Step\" IN ('Idle', 'AwaitingFirstName', 'AwaitingLastName')");
        }
    }
}
