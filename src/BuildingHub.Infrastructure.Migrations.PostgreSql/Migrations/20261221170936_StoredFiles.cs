using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace BuildingHub.Infrastructure.Migrations.PostgreSql.Migrations
{
    /// <inheritdoc />
    public partial class StoredFiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "Files");

            migrationBuilder.AddColumn<long>(
                name: "ReceiptFileId",
                schema: "Billing",
                table: "SubscriptionClaim",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "ScreenshotFileId",
                schema: "Support",
                table: "Feedback",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "StoredFile",
                schema: "Files",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: true),
                    StorageKey = table.Column<string>(type: "character(64)", unicode: false, fixedLength: true, maxLength: 64, nullable: false),
                    OriginalName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Size = table.Column<long>(type: "bigint", nullable: false),
                    Sha256 = table.Column<string>(type: "character(64)", unicode: false, fixedLength: true, maxLength: 64, nullable: false),
                    UploadedByUserId = table.Column<long>(type: "bigint", nullable: false),
                    UploadedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LinkedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StoredFile", x => x.Id);
                    table.CheckConstraint("CK_StoredFile_Linked", "\"TenantId\" IS NULL OR \"LinkedAt\" IS NOT NULL");
                    table.CheckConstraint("CK_StoredFile_Size", "\"Size\" > 0");
                    table.CheckConstraint("CK_StoredFile_Type", "\"Type\" IN ('Jpeg', 'Png', 'WebP', 'Pdf')");
                    table.ForeignKey(
                        name: "FK_StoredFile_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StoredFile_UserAccount_UploadedByUserId",
                        column: x => x.UploadedByUserId,
                        principalSchema: "Access",
                        principalTable: "UserAccount",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TicketAttachment",
                schema: "Support",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    TicketMessageId = table.Column<long>(type: "bigint", nullable: false),
                    FileId = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TicketAttachment", x => x.Id);
                    table.UniqueConstraint("AK_TicketAttachment_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_TicketAttachment_StoredFile_FileId",
                        column: x => x.FileId,
                        principalSchema: "Files",
                        principalTable: "StoredFile",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TicketAttachment_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TicketAttachment_TicketMessage_TenantId_TicketMessageId",
                        columns: x => new { x.TenantId, x.TicketMessageId },
                        principalSchema: "Support",
                        principalTable: "TicketMessage",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionClaim_ReceiptFileId",
                schema: "Billing",
                table: "SubscriptionClaim",
                column: "ReceiptFileId",
                unique: true,
                filter: "\"ReceiptFileId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Feedback_ScreenshotFileId",
                schema: "Support",
                table: "Feedback",
                column: "ScreenshotFileId",
                unique: true,
                filter: "\"ScreenshotFileId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_StoredFile_StorageKey",
                schema: "Files",
                table: "StoredFile",
                column: "StorageKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StoredFile_TenantId",
                schema: "Files",
                table: "StoredFile",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_StoredFile_Unused",
                schema: "Files",
                table: "StoredFile",
                columns: new[] { "UploadedByUserId", "UploadedAt" },
                filter: "\"LinkedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_TicketAttachment_FileId",
                schema: "Support",
                table: "TicketAttachment",
                column: "FileId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TicketAttachment_TenantId_TicketMessageId",
                schema: "Support",
                table: "TicketAttachment",
                columns: new[] { "TenantId", "TicketMessageId" });

            migrationBuilder.AddForeignKey(
                name: "FK_Feedback_StoredFile_ScreenshotFileId",
                schema: "Support",
                table: "Feedback",
                column: "ScreenshotFileId",
                principalSchema: "Files",
                principalTable: "StoredFile",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_SubscriptionClaim_StoredFile_ReceiptFileId",
                schema: "Billing",
                table: "SubscriptionClaim",
                column: "ReceiptFileId",
                principalSchema: "Files",
                principalTable: "StoredFile",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Feedback_StoredFile_ScreenshotFileId",
                schema: "Support",
                table: "Feedback");

            migrationBuilder.DropForeignKey(
                name: "FK_SubscriptionClaim_StoredFile_ReceiptFileId",
                schema: "Billing",
                table: "SubscriptionClaim");

            migrationBuilder.DropTable(
                name: "TicketAttachment",
                schema: "Support");

            migrationBuilder.DropTable(
                name: "StoredFile",
                schema: "Files");

            migrationBuilder.DropIndex(
                name: "IX_SubscriptionClaim_ReceiptFileId",
                schema: "Billing",
                table: "SubscriptionClaim");

            migrationBuilder.DropIndex(
                name: "IX_Feedback_ScreenshotFileId",
                schema: "Support",
                table: "Feedback");

            migrationBuilder.DropColumn(
                name: "ReceiptFileId",
                schema: "Billing",
                table: "SubscriptionClaim");

            migrationBuilder.DropColumn(
                name: "ScreenshotFileId",
                schema: "Support",
                table: "Feedback");
        }
    }
}
