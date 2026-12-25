using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace BuildingHub.Infrastructure.Migrations.PostgreSql.Migrations
{
    /// <inheritdoc />
    public partial class OpeningBalances : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Obligation_Line",
                schema: "Charges",
                table: "Obligation");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Obligation_Kind",
                schema: "Charges",
                table: "Obligation");

            migrationBuilder.DropCheckConstraint(
                name: "CK_JournalEntry_Kind",
                schema: "Ledger",
                table: "JournalEntry");

            migrationBuilder.AlterColumn<long>(
                name: "ChargeLineId",
                schema: "Charges",
                table: "Obligation",
                type: "bigint",
                nullable: true,
                oldClrType: typeof(long),
                oldType: "bigint");

            migrationBuilder.CreateTable(
                name: "OpeningBalances",
                schema: "Ledger",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    ConfirmedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ConfirmedByUserId = table.Column<long>(type: "bigint", nullable: true),
                    BankAccountId = table.Column<long>(type: "bigint", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OpeningBalances", x => x.Id);
                    table.UniqueConstraint("AK_OpeningBalances_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_OpeningBalances_Confirmed", "(\"ConfirmedAt\" IS NULL AND \"ConfirmedByUserId\" IS NULL AND \"BankAccountId\" IS NULL) OR (\"ConfirmedAt\" IS NOT NULL AND \"ConfirmedByUserId\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_OpeningBalances_MoneyAccount_TenantId_BankAccountId",
                        columns: x => new { x.TenantId, x.BankAccountId },
                        principalSchema: "Treasury",
                        principalTable: "MoneyAccount",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OpeningBalances_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OpeningBalances_UserAccount_ConfirmedByUserId",
                        column: x => x.ConfirmedByUserId,
                        principalSchema: "Access",
                        principalTable: "UserAccount",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "OpeningFigure",
                schema: "Ledger",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    OpeningBalancesId = table.Column<long>(type: "bigint", nullable: false),
                    Kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Fund = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    TenureId = table.Column<long>(type: "bigint", nullable: true),
                    ManagementTermId = table.Column<long>(type: "bigint", nullable: true),
                    Amount = table.Column<long>(type: "bigint", nullable: false),
                    OwedSince = table.Column<DateOnly>(type: "date", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OpeningFigure", x => x.Id);
                    table.UniqueConstraint("AK_OpeningFigure_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_OpeningFigure_Amount", "\"Amount\" > 0");
                    table.CheckConstraint("CK_OpeningFigure_Fund", "\"Fund\" IN ('Owner', 'ResidentOperating', 'Reserve', 'ShortfallCoverage')");
                    table.CheckConstraint("CK_OpeningFigure_Kind", "\"Kind\" IN ('Bank', 'CashBox', 'Debt', 'Credit', 'OwedToManager')");
                    table.CheckConstraint("CK_OpeningFigure_OwedSince", "\"OwedSince\" IS NULL OR \"Kind\" = 'Debt'");
                    table.CheckConstraint("CK_OpeningFigure_Owner", "(\"Kind\" IN ('Bank', 'CashBox') AND \"TenureId\" IS NULL AND \"ManagementTermId\" IS NULL) OR (\"Kind\" IN ('Debt', 'Credit') AND \"TenureId\" IS NOT NULL AND \"ManagementTermId\" IS NULL) OR (\"Kind\" = 'OwedToManager' AND \"TenureId\" IS NULL AND \"ManagementTermId\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_OpeningFigure_ManagementTerm_TenantId_ManagementTermId",
                        columns: x => new { x.TenantId, x.ManagementTermId },
                        principalSchema: "Access",
                        principalTable: "ManagementTerm",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OpeningFigure_OpeningBalances_TenantId_OpeningBalancesId",
                        columns: x => new { x.TenantId, x.OpeningBalancesId },
                        principalSchema: "Ledger",
                        principalTable: "OpeningBalances",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_OpeningFigure_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OpeningFigure_Tenure_TenantId_TenureId",
                        columns: x => new { x.TenantId, x.TenureId },
                        principalSchema: "People",
                        principalTable: "Tenure",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Obligation_Line",
                schema: "Charges",
                table: "Obligation",
                columns: new[] { "TenantId", "ChargeLineId", "TenureId", "Kind" },
                unique: true,
                filter: "\"ChargeLineId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Obligation_Opening",
                schema: "Charges",
                table: "Obligation",
                columns: new[] { "TenantId", "TenureId", "Fund" },
                unique: true,
                filter: "\"Kind\" = 'Opening' AND \"IsCancelled\" = 'false'");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Obligation_Kind",
                schema: "Charges",
                table: "Obligation",
                sql: "\"Kind\" IN ('Charge', 'Buffer', 'Opening')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Obligation_Opening",
                schema: "Charges",
                table: "Obligation",
                sql: "(\"Kind\" = 'Opening' AND \"ChargeLineId\" IS NULL) OR (\"Kind\" <> 'Opening' AND \"ChargeLineId\" IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_JournalEntry_Kind",
                schema: "Ledger",
                table: "JournalEntry",
                sql: "\"Kind\" IN ('Charge', 'Payment', 'Expense', 'CashDeposit', 'Adjusting', 'Reversal', 'YearClose', 'OtherIncome', 'Reimbursement', 'FundTransfer', 'AccountTransfer', 'Opening')");

            migrationBuilder.CreateIndex(
                name: "IX_OpeningBalances_Building",
                schema: "Ledger",
                table: "OpeningBalances",
                column: "TenantId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OpeningBalances_ConfirmedByUserId",
                schema: "Ledger",
                table: "OpeningBalances",
                column: "ConfirmedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_OpeningBalances_TenantId_BankAccountId",
                schema: "Ledger",
                table: "OpeningBalances",
                columns: new[] { "TenantId", "BankAccountId" });

            migrationBuilder.CreateIndex(
                name: "IX_OpeningFigure_Money",
                schema: "Ledger",
                table: "OpeningFigure",
                columns: new[] { "TenantId", "Kind", "Fund" },
                unique: true,
                filter: "\"TenureId\" IS NULL AND \"ManagementTermId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_OpeningFigure_TenantId_ManagementTermId",
                schema: "Ledger",
                table: "OpeningFigure",
                columns: new[] { "TenantId", "ManagementTermId" });

            migrationBuilder.CreateIndex(
                name: "IX_OpeningFigure_TenantId_OpeningBalancesId",
                schema: "Ledger",
                table: "OpeningFigure",
                columns: new[] { "TenantId", "OpeningBalancesId" });

            migrationBuilder.CreateIndex(
                name: "IX_OpeningFigure_TenantId_TenureId",
                schema: "Ledger",
                table: "OpeningFigure",
                columns: new[] { "TenantId", "TenureId" });

            migrationBuilder.CreateIndex(
                name: "IX_OpeningFigure_Tenure",
                schema: "Ledger",
                table: "OpeningFigure",
                columns: new[] { "TenantId", "Kind", "Fund", "TenureId" },
                unique: true,
                filter: "\"TenureId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_OpeningFigure_Term",
                schema: "Ledger",
                table: "OpeningFigure",
                columns: new[] { "TenantId", "Fund", "ManagementTermId" },
                unique: true,
                filter: "\"ManagementTermId\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OpeningFigure",
                schema: "Ledger");

            migrationBuilder.DropTable(
                name: "OpeningBalances",
                schema: "Ledger");

            migrationBuilder.DropIndex(
                name: "IX_Obligation_Line",
                schema: "Charges",
                table: "Obligation");

            migrationBuilder.DropIndex(
                name: "IX_Obligation_Opening",
                schema: "Charges",
                table: "Obligation");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Obligation_Kind",
                schema: "Charges",
                table: "Obligation");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Obligation_Opening",
                schema: "Charges",
                table: "Obligation");

            migrationBuilder.DropCheckConstraint(
                name: "CK_JournalEntry_Kind",
                schema: "Ledger",
                table: "JournalEntry");

            migrationBuilder.AlterColumn<long>(
                name: "ChargeLineId",
                schema: "Charges",
                table: "Obligation",
                type: "bigint",
                nullable: false,
                defaultValue: 0L,
                oldClrType: typeof(long),
                oldType: "bigint",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Obligation_Line",
                schema: "Charges",
                table: "Obligation",
                columns: new[] { "TenantId", "ChargeLineId", "TenureId", "Kind" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Obligation_Kind",
                schema: "Charges",
                table: "Obligation",
                sql: "\"Kind\" IN ('Charge', 'Buffer')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_JournalEntry_Kind",
                schema: "Ledger",
                table: "JournalEntry",
                sql: "\"Kind\" IN ('Charge', 'Payment', 'Expense', 'CashDeposit', 'Adjusting', 'Reversal', 'YearClose', 'OtherIncome', 'Reimbursement', 'FundTransfer', 'AccountTransfer')");
        }
    }
}
