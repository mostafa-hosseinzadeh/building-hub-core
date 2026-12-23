using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildingHub.Infrastructure.Migrations.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class Blocks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Apartment_Number",
                schema: "Building",
                table: "Apartment");

            migrationBuilder.AddColumn<long>(
                name: "BlockId",
                schema: "Rules",
                table: "Rule",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "BlockId",
                schema: "Ledger",
                table: "JournalLine",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "BlockId",
                schema: "Building",
                table: "Apartment",
                type: "bigint",
                nullable: false);

            migrationBuilder.CreateTable(
                name: "Block",
                schema: "Building",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Block", x => x.Id);
                    table.UniqueConstraint("AK_Block_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_Block_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Rule_TenantId_BlockId",
                schema: "Rules",
                table: "Rule",
                columns: new[] { "TenantId", "BlockId" });

            migrationBuilder.CreateIndex(
                name: "IX_JournalLine_TenantId_BlockId",
                schema: "Ledger",
                table: "JournalLine",
                columns: new[] { "TenantId", "BlockId" });

            migrationBuilder.CreateIndex(
                name: "IX_Apartment_Number",
                schema: "Building",
                table: "Apartment",
                columns: new[] { "TenantId", "BlockId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Block_Name",
                schema: "Building",
                table: "Block",
                columns: new[] { "TenantId", "Name" },
                unique: true,
                filter: "[Name] IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_Apartment_Block_TenantId_BlockId",
                schema: "Building",
                table: "Apartment",
                columns: new[] { "TenantId", "BlockId" },
                principalSchema: "Building",
                principalTable: "Block",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_JournalLine_Block_TenantId_BlockId",
                schema: "Ledger",
                table: "JournalLine",
                columns: new[] { "TenantId", "BlockId" },
                principalSchema: "Building",
                principalTable: "Block",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Rule_Block_TenantId_BlockId",
                schema: "Rules",
                table: "Rule",
                columns: new[] { "TenantId", "BlockId" },
                principalSchema: "Building",
                principalTable: "Block",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Apartment_Block_TenantId_BlockId",
                schema: "Building",
                table: "Apartment");

            migrationBuilder.DropForeignKey(
                name: "FK_JournalLine_Block_TenantId_BlockId",
                schema: "Ledger",
                table: "JournalLine");

            migrationBuilder.DropForeignKey(
                name: "FK_Rule_Block_TenantId_BlockId",
                schema: "Rules",
                table: "Rule");

            migrationBuilder.DropTable(
                name: "Block",
                schema: "Building");

            migrationBuilder.DropIndex(
                name: "IX_Rule_TenantId_BlockId",
                schema: "Rules",
                table: "Rule");

            migrationBuilder.DropIndex(
                name: "IX_JournalLine_TenantId_BlockId",
                schema: "Ledger",
                table: "JournalLine");

            migrationBuilder.DropIndex(
                name: "IX_Apartment_Number",
                schema: "Building",
                table: "Apartment");

            migrationBuilder.DropColumn(
                name: "BlockId",
                schema: "Rules",
                table: "Rule");

            migrationBuilder.DropColumn(
                name: "BlockId",
                schema: "Ledger",
                table: "JournalLine");

            migrationBuilder.DropColumn(
                name: "BlockId",
                schema: "Building",
                table: "Apartment");

            migrationBuilder.CreateIndex(
                name: "IX_Apartment_Number",
                schema: "Building",
                table: "Apartment",
                columns: new[] { "TenantId", "Number" },
                unique: true);
        }
    }
}
