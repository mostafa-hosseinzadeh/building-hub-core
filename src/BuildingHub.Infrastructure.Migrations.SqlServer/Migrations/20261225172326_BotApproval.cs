using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildingHub.Infrastructure.Migrations.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class BotApproval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "PasswordSetThroughBot",
                schema: "Access",
                table: "UserAccount",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "ApprovalRequest",
                schema: "Access",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    SessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Purpose = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    TenantId = table.Column<long>(type: "bigint", nullable: true),
                    TargetId = table.Column<long>(type: "bigint", nullable: true),
                    MessengerAccountId = table.Column<long>(type: "bigint", nullable: false),
                    Number = table.Column<int>(type: "int", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    AnsweredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    UsedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ApprovalRequest", x => x.Id);
                    table.CheckConstraint("CK_ApprovalRequest_Purpose", "(\"Purpose\" = 'SignIn' AND \"Number\" IS NOT NULL AND \"TenantId\" IS NULL AND \"TargetId\" IS NULL) OR (\"Purpose\" <> 'SignIn' AND \"Number\" IS NULL AND \"TenantId\" IS NOT NULL)");
                    table.CheckConstraint("CK_ApprovalRequest_Status", "\"Status\" IN ('Pending', 'Approved', 'Rejected', 'Revoked', 'Used')");
                    table.ForeignKey(
                        name: "FK_ApprovalRequest_MessengerAccount_MessengerAccountId",
                        column: x => x.MessengerAccountId,
                        principalSchema: "Messaging",
                        principalTable: "MessengerAccount",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ApprovalRequest_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ApprovalRequest_UserAccount_UserId",
                        column: x => x.UserId,
                        principalSchema: "Access",
                        principalTable: "UserAccount",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ApprovalRequest_MessengerAccountId",
                schema: "Access",
                table: "ApprovalRequest",
                column: "MessengerAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_ApprovalRequest_Open",
                schema: "Access",
                table: "ApprovalRequest",
                column: "UserId",
                unique: true,
                filter: "\"Status\" IN ('Pending', 'Approved')");

            migrationBuilder.CreateIndex(
                name: "IX_ApprovalRequest_TenantId",
                schema: "Access",
                table: "ApprovalRequest",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_ApprovalRequest_UserId_CreatedAt",
                schema: "Access",
                table: "ApprovalRequest",
                columns: new[] { "UserId", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ApprovalRequest",
                schema: "Access");

            migrationBuilder.DropColumn(
                name: "PasswordSetThroughBot",
                schema: "Access",
                table: "UserAccount");
        }
    }
}
