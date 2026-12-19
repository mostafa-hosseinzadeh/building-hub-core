using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace BuildingHub.Infrastructure.Migrations.PostgreSql.Migrations
{
    /// <inheritdoc />
    public partial class TicketsAndFeedback : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "Support");

            migrationBuilder.CreateTable(
                name: "Feedback",
                schema: "Support",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    Kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Message = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    Page = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    SentAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Reply = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    RepliedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RepliedByUserId = table.Column<long>(type: "bigint", nullable: true),
                    ReplyUnread = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Feedback", x => x.Id);
                    table.CheckConstraint("CK_Feedback_Kind", "\"Kind\" IN ('Idea', 'Problem', 'Praise')");
                    table.CheckConstraint("CK_Feedback_Reply", "(\"Reply\" IS NULL AND \"RepliedAt\" IS NULL AND \"RepliedByUserId\" IS NULL) OR (\"Reply\" IS NOT NULL AND \"RepliedAt\" IS NOT NULL AND \"RepliedByUserId\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_Feedback_UserAccount_RepliedByUserId",
                        column: x => x.RepliedByUserId,
                        principalSchema: "Access",
                        principalTable: "UserAccount",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Feedback_UserAccount_UserId",
                        column: x => x.UserId,
                        principalSchema: "Access",
                        principalTable: "UserAccount",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Ticket",
                schema: "Support",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    Category = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Subject = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    State = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    OpenedByUserId = table.Column<long>(type: "bigint", nullable: false),
                    OpenedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastActivityAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    WaitingSince = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EndedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RequestedRoute = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    PartyId = table.Column<long>(type: "bigint", nullable: true),
                    Mobile = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Decision = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DecidedByUserId = table.Column<long>(type: "bigint", nullable: true),
                    UnreadByManager = table.Column<bool>(type: "boolean", nullable: false),
                    UnreadByAdministrator = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Ticket", x => x.Id);
                    table.UniqueConstraint("AK_Ticket_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_Ticket_Category", "\"Category\" IN ('RouteChange', 'ManualVerification', 'AccountRecovery', 'BackupRestore', 'Subscription', 'Bug', 'Other')");
                    table.CheckConstraint("CK_Ticket_Decision", "(\"Decision\" IS NULL AND \"DecidedAt\" IS NULL AND \"DecidedByUserId\" IS NULL) OR (\"Decision\" IS NOT NULL AND \"DecidedAt\" IS NOT NULL AND \"DecidedByUserId\" IS NOT NULL)");
                    table.CheckConstraint("CK_Ticket_Ended", "(\"State\" IN ('Resolved', 'Closed') AND \"EndedAt\" IS NOT NULL) OR (\"State\" NOT IN ('Resolved', 'Closed') AND \"EndedAt\" IS NULL)");
                    table.CheckConstraint("CK_Ticket_State", "\"State\" IN ('Open', 'WaitingForManager', 'WaitingForAdministrator', 'Resolved', 'Closed')");
                    table.CheckConstraint("CK_Ticket_TypedData", "(\"Category\" = 'RouteChange' AND \"RequestedRoute\" IS NOT NULL AND \"PartyId\" IS NULL AND \"Mobile\" IS NULL) OR (\"Category\" = 'ManualVerification' AND \"RequestedRoute\" IS NULL AND \"PartyId\" IS NOT NULL AND \"Mobile\" IS NOT NULL) OR (\"Category\" NOT IN ('RouteChange', 'ManualVerification') AND \"RequestedRoute\" IS NULL AND \"PartyId\" IS NULL AND \"Mobile\" IS NULL)");
                    table.CheckConstraint("CK_Ticket_Waiting", "\"WaitingSince\" IS NULL OR \"State\" IN ('Open', 'WaitingForAdministrator')");
                    table.ForeignKey(
                        name: "FK_Ticket_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Ticket_UserAccount_DecidedByUserId",
                        column: x => x.DecidedByUserId,
                        principalSchema: "Access",
                        principalTable: "UserAccount",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Ticket_UserAccount_OpenedByUserId",
                        column: x => x.OpenedByUserId,
                        principalSchema: "Access",
                        principalTable: "UserAccount",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TicketMessage",
                schema: "Support",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    TicketId = table.Column<long>(type: "bigint", nullable: false),
                    AuthorUserId = table.Column<long>(type: "bigint", nullable: false),
                    ByAdministrator = table.Column<bool>(type: "boolean", nullable: false),
                    Body = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    SentAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TicketMessage", x => x.Id);
                    table.UniqueConstraint("AK_TicketMessage_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_TicketMessage_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TicketMessage_Ticket_TenantId_TicketId",
                        columns: x => new { x.TenantId, x.TicketId },
                        principalSchema: "Support",
                        principalTable: "Ticket",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TicketMessage_UserAccount_AuthorUserId",
                        column: x => x.AuthorUserId,
                        principalSchema: "Access",
                        principalTable: "UserAccount",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Feedback_RepliedByUserId",
                schema: "Support",
                table: "Feedback",
                column: "RepliedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_Feedback_SentAt",
                schema: "Support",
                table: "Feedback",
                column: "SentAt");

            migrationBuilder.CreateIndex(
                name: "IX_Feedback_UserId_SentAt",
                schema: "Support",
                table: "Feedback",
                columns: new[] { "UserId", "SentAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Ticket_DecidedByUserId",
                schema: "Support",
                table: "Ticket",
                column: "DecidedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_Ticket_LastActivityAt",
                schema: "Support",
                table: "Ticket",
                column: "LastActivityAt");

            migrationBuilder.CreateIndex(
                name: "IX_Ticket_OpenedByUserId",
                schema: "Support",
                table: "Ticket",
                column: "OpenedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_Ticket_TenantId_LastActivityAt",
                schema: "Support",
                table: "Ticket",
                columns: new[] { "TenantId", "LastActivityAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Ticket_WaitingSince",
                schema: "Support",
                table: "Ticket",
                column: "WaitingSince");

            migrationBuilder.CreateIndex(
                name: "IX_TicketMessage_AuthorUserId",
                schema: "Support",
                table: "TicketMessage",
                column: "AuthorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_TicketMessage_TenantId_TicketId_SentAt",
                schema: "Support",
                table: "TicketMessage",
                columns: new[] { "TenantId", "TicketId", "SentAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Feedback",
                schema: "Support");

            migrationBuilder.DropTable(
                name: "TicketMessage",
                schema: "Support");

            migrationBuilder.DropTable(
                name: "Ticket",
                schema: "Support");
        }
    }
}
