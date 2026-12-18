using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace BuildingHub.Infrastructure.Migrations.PostgreSql.Migrations
{
    /// <inheritdoc />
    public partial class PlatformBot : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_UserAccount_PhoneNumber",
                schema: "Access",
                table: "UserAccount");

            migrationBuilder.DropIndex(
                name: "IX_Person_Mobile",
                schema: "Identity",
                table: "Person");

            migrationBuilder.EnsureSchema(
                name: "Messaging");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "BotConnectedAt",
                schema: "System",
                table: "PlatformSettings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BotProxyProtected",
                schema: "System",
                table: "PlatformSettings",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BotTokenProtected",
                schema: "System",
                table: "PlatformSettings",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BotWebhookSecretProtected",
                schema: "System",
                table: "PlatformSettings",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Mobile",
                schema: "Identity",
                table: "Person",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "MobileReleasedAt",
                schema: "Identity",
                table: "Person",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Conversation",
                schema: "Messaging",
                columns: table => new
                {
                    Messenger = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ChatId = table.Column<long>(type: "bigint", nullable: false),
                    ProviderUserId = table.Column<long>(type: "bigint", nullable: false),
                    Step = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ProvedMobile = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    FirstName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ConnectUserId = table.Column<long>(type: "bigint", nullable: true),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Conversation", x => new { x.Messenger, x.ChatId });
                    table.CheckConstraint("CK_Conversation_Messenger", "\"Messenger\" IN ('Bale', 'Telegram')");
                    table.CheckConstraint("CK_Conversation_Step", "\"Step\" IN ('Idle', 'AwaitingFirstName', 'AwaitingLastName')");
                });

            migrationBuilder.CreateTable(
                name: "MessengerAccount",
                schema: "Messaging",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Messenger = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ProviderUserId = table.Column<long>(type: "bigint", nullable: false),
                    ChatId = table.Column<long>(type: "bigint", nullable: false),
                    PersonId = table.Column<long>(type: "bigint", nullable: false),
                    VerifiedMobile = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    LinkedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EndedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MessengerAccount", x => x.Id);
                    table.CheckConstraint("CK_MessengerAccount_Messenger", "\"Messenger\" IN ('Bale', 'Telegram')");
                    table.ForeignKey(
                        name: "FK_MessengerAccount_Person_PersonId",
                        column: x => x.PersonId,
                        principalSchema: "Identity",
                        principalTable: "Person",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "OneTimeLink",
                schema: "Access",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    Purpose = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    TokenHash = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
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
                    table.PrimaryKey("PK_OneTimeLink", x => x.Id);
                    table.CheckConstraint("CK_OneTimeLink_Purpose", "\"Purpose\" IN ('SignIn', 'PasswordReset', 'Connect')");
                    table.ForeignKey(
                        name: "FK_OneTimeLink_UserAccount_UserId",
                        column: x => x.UserId,
                        principalSchema: "Access",
                        principalTable: "UserAccount",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "OutboundMessage",
                schema: "Messaging",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Messenger = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ChatId = table.Column<long>(type: "bigint", nullable: false),
                    Text = table.Column<string>(type: "character varying(4096)", maxLength: 4096, nullable: true),
                    Status = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    NextAttemptAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SentAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastError = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OutboundMessage", x => x.Id);
                    table.CheckConstraint("CK_OutboundMessage_Messenger", "\"Messenger\" IN ('Bale', 'Telegram')");
                    table.CheckConstraint("CK_OutboundMessage_Status", "\"Status\" IN ('Pending', 'Sent', 'Failed')");
                });

            migrationBuilder.CreateTable(
                name: "ReceivedUpdate",
                schema: "Messaging",
                columns: table => new
                {
                    Messenger = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    UpdateId = table.Column<long>(type: "bigint", nullable: false),
                    ReceivedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReceivedUpdate", x => new { x.Messenger, x.UpdateId });
                    table.CheckConstraint("CK_ReceivedUpdate_Messenger", "\"Messenger\" IN ('Bale', 'Telegram')");
                });

            migrationBuilder.CreateIndex(
                name: "IX_UserAccount_PhoneNumber",
                schema: "Access",
                table: "UserAccount",
                column: "PhoneNumber",
                unique: true,
                filter: "\"PhoneNumberConfirmed\"");

            migrationBuilder.CreateIndex(
                name: "IX_Person_Mobile",
                schema: "Identity",
                table: "Person",
                column: "Mobile",
                unique: true,
                filter: "\"Mobile\" IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Person_Mobile",
                schema: "Identity",
                table: "Person",
                sql: "\"Mobile\" IS NOT NULL OR \"MobileReleasedAt\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MessengerAccount_Messenger_ProviderUserId",
                schema: "Messaging",
                table: "MessengerAccount",
                columns: new[] { "Messenger", "ProviderUserId" },
                unique: true,
                filter: "\"EndedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MessengerAccount_PersonId_Messenger",
                schema: "Messaging",
                table: "MessengerAccount",
                columns: new[] { "PersonId", "Messenger" },
                unique: true,
                filter: "\"EndedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_OneTimeLink_TokenHash",
                schema: "Access",
                table: "OneTimeLink",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OneTimeLink_UserId",
                schema: "Access",
                table: "OneTimeLink",
                column: "UserId",
                filter: "\"UsedAt\" IS NULL AND \"RevokedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_OutboundMessage_Status_NextAttemptAt",
                schema: "Messaging",
                table: "OutboundMessage",
                columns: new[] { "Status", "NextAttemptAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ReceivedUpdate_ReceivedAt",
                schema: "Messaging",
                table: "ReceivedUpdate",
                column: "ReceivedAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Conversation",
                schema: "Messaging");

            migrationBuilder.DropTable(
                name: "MessengerAccount",
                schema: "Messaging");

            migrationBuilder.DropTable(
                name: "OneTimeLink",
                schema: "Access");

            migrationBuilder.DropTable(
                name: "OutboundMessage",
                schema: "Messaging");

            migrationBuilder.DropTable(
                name: "ReceivedUpdate",
                schema: "Messaging");

            migrationBuilder.DropIndex(
                name: "IX_UserAccount_PhoneNumber",
                schema: "Access",
                table: "UserAccount");

            migrationBuilder.DropIndex(
                name: "IX_Person_Mobile",
                schema: "Identity",
                table: "Person");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Person_Mobile",
                schema: "Identity",
                table: "Person");

            migrationBuilder.DropColumn(
                name: "BotConnectedAt",
                schema: "System",
                table: "PlatformSettings");

            migrationBuilder.DropColumn(
                name: "BotProxyProtected",
                schema: "System",
                table: "PlatformSettings");

            migrationBuilder.DropColumn(
                name: "BotTokenProtected",
                schema: "System",
                table: "PlatformSettings");

            migrationBuilder.DropColumn(
                name: "BotWebhookSecretProtected",
                schema: "System",
                table: "PlatformSettings");

            migrationBuilder.DropColumn(
                name: "MobileReleasedAt",
                schema: "Identity",
                table: "Person");

            migrationBuilder.AlterColumn<string>(
                name: "Mobile",
                schema: "Identity",
                table: "Person",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_UserAccount_PhoneNumber",
                schema: "Access",
                table: "UserAccount",
                column: "PhoneNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Person_Mobile",
                schema: "Identity",
                table: "Person",
                column: "Mobile",
                unique: true);
        }
    }
}
