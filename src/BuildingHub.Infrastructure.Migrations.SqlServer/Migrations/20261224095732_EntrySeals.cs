using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildingHub.Infrastructure.Migrations.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class EntrySeals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "EntrySeal",
                schema: "Ledger",
                columns: table => new
                {
                    JournalEntryId = table.Column<long>(type: "bigint", nullable: false),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    FiscalYearId = table.Column<long>(type: "bigint", nullable: false),
                    Number = table.Column<long>(type: "bigint", nullable: false),
                    Format = table.Column<int>(type: "int", nullable: false),
                    KeyId = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    Content = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    PreviousSignature = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    Signature = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EntrySeal", x => x.JournalEntryId);
                    table.ForeignKey(
                        name: "FK_EntrySeal_FiscalYear_TenantId_FiscalYearId",
                        columns: x => new { x.TenantId, x.FiscalYearId },
                        principalSchema: "Ledger",
                        principalTable: "FiscalYear",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EntrySeal_JournalEntry_TenantId_JournalEntryId",
                        columns: x => new { x.TenantId, x.JournalEntryId },
                        principalSchema: "Ledger",
                        principalTable: "JournalEntry",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EntrySeal_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EntrySeal_Number",
                schema: "Ledger",
                table: "EntrySeal",
                columns: new[] { "TenantId", "FiscalYearId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EntrySeal_TenantId_JournalEntryId",
                schema: "Ledger",
                table: "EntrySeal",
                columns: new[] { "TenantId", "JournalEntryId" },
                unique: true);

            migrationBuilder.SqlInBatches(LedgerSql.Seals);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlInBatches(LedgerSql.SealsDown);

            migrationBuilder.DropTable(
                name: "EntrySeal",
                schema: "Ledger");
        }
    }
}
