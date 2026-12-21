using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace BuildingHub.Infrastructure.Migrations.PostgreSql.Migrations
{
    /// <inheritdoc />
    public partial class Ledger : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Building_FiscalYearStartDay",
                schema: "Building",
                table: "Building");

            migrationBuilder.EnsureSchema(
                name: "Ledger");

            migrationBuilder.CreateTable(
                name: "Account",
                schema: "Ledger",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    Code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    NameFa = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    NameEn = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    IsSystem = table.Column<bool>(type: "boolean", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Account", x => x.Id);
                    table.UniqueConstraint("AK_Account_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_Account_Type", "\"Type\" IN ('Asset', 'Liability', 'FundBalance', 'Income', 'OperationalExpense', 'CapitalExpense', 'ExceptionalExpense')");
                    table.ForeignKey(
                        name: "FK_Account_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FiscalYear",
                schema: "Ledger",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ClosedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ClosedByUserId = table.Column<long>(type: "bigint", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FiscalYear", x => x.Id);
                    table.UniqueConstraint("AK_FiscalYear_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_FiscalYear_Closed", "(\"Status\" = 'Open' AND \"ClosedAt\" IS NULL AND \"ClosedByUserId\" IS NULL) OR (\"Status\" = 'Closed' AND \"ClosedAt\" IS NOT NULL AND \"ClosedByUserId\" IS NOT NULL)");
                    table.CheckConstraint("CK_FiscalYear_Dates", "\"EndDate\" >= \"StartDate\"");
                    table.CheckConstraint("CK_FiscalYear_Status", "\"Status\" IN ('Open', 'Closed')");
                    table.ForeignKey(
                        name: "FK_FiscalYear_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FiscalYear_UserAccount_ClosedByUserId",
                        column: x => x.ClosedByUserId,
                        principalSchema: "Access",
                        principalTable: "UserAccount",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Fund",
                schema: "Ledger",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    Code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    NameFa = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    NameEn = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Fund", x => x.Id);
                    table.UniqueConstraint("AK_Fund_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_Fund_Code", "\"Code\" IN ('Owner', 'ResidentOperating', 'Reserve', 'ShortfallCoverage')");
                    table.ForeignKey(
                        name: "FK_Fund_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EntryNumberCounter",
                schema: "Ledger",
                columns: table => new
                {
                    FiscalYearId = table.Column<long>(type: "bigint", nullable: false),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    NextNumber = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EntryNumberCounter", x => x.FiscalYearId);
                    table.CheckConstraint("CK_EntryNumberCounter_NextNumber", "\"NextNumber\" >= 1");
                    table.ForeignKey(
                        name: "FK_EntryNumberCounter_FiscalYear_TenantId_FiscalYearId",
                        columns: x => new { x.TenantId, x.FiscalYearId },
                        principalSchema: "Ledger",
                        principalTable: "FiscalYear",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EntryNumberCounter_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "JournalEntry",
                schema: "Ledger",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    FiscalYearId = table.Column<long>(type: "bigint", nullable: false),
                    Number = table.Column<long>(type: "bigint", nullable: false),
                    EntryDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    SourceType = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    SourceId = table.Column<long>(type: "bigint", nullable: true),
                    ReversesEntryId = table.Column<long>(type: "bigint", nullable: true),
                    PostedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PostedByUserId = table.Column<long>(type: "bigint", nullable: true),
                    ManagementTermId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JournalEntry", x => x.Id);
                    table.UniqueConstraint("AK_JournalEntry_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_JournalEntry_Kind", "\"Kind\" IN ('Charge', 'Payment', 'Expense', 'CashDeposit', 'Adjusting', 'Reversal', 'YearClose')");
                    table.CheckConstraint("CK_JournalEntry_Number", "\"Number\" >= 1");
                    table.CheckConstraint("CK_JournalEntry_Reverses", "(\"Kind\" = 'Reversal' AND \"ReversesEntryId\" IS NOT NULL) OR (\"Kind\" <> 'Reversal' AND \"ReversesEntryId\" IS NULL)");
                    table.CheckConstraint("CK_JournalEntry_Source", "(\"SourceType\" IS NULL AND \"SourceId\" IS NULL) OR (\"SourceType\" IS NOT NULL AND \"SourceId\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_JournalEntry_FiscalYear_TenantId_FiscalYearId",
                        columns: x => new { x.TenantId, x.FiscalYearId },
                        principalSchema: "Ledger",
                        principalTable: "FiscalYear",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_JournalEntry_JournalEntry_TenantId_ReversesEntryId",
                        columns: x => new { x.TenantId, x.ReversesEntryId },
                        principalSchema: "Ledger",
                        principalTable: "JournalEntry",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_JournalEntry_ManagementTerm_TenantId_ManagementTermId",
                        columns: x => new { x.TenantId, x.ManagementTermId },
                        principalSchema: "Access",
                        principalTable: "ManagementTerm",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_JournalEntry_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_JournalEntry_UserAccount_PostedByUserId",
                        column: x => x.PostedByUserId,
                        principalSchema: "Access",
                        principalTable: "UserAccount",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "JournalLine",
                schema: "Ledger",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    JournalEntryId = table.Column<long>(type: "bigint", nullable: false),
                    AccountId = table.Column<long>(type: "bigint", nullable: false),
                    FundId = table.Column<long>(type: "bigint", nullable: false),
                    Debit = table.Column<long>(type: "bigint", nullable: false),
                    Credit = table.Column<long>(type: "bigint", nullable: false),
                    TenureId = table.Column<long>(type: "bigint", nullable: true),
                    ManagementTermId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JournalLine", x => x.Id);
                    table.CheckConstraint("CK_JournalLine_DebitXorCredit", "(\"Debit\" > 0 AND \"Credit\" = 0) OR (\"Credit\" > 0 AND \"Debit\" = 0)");
                    table.ForeignKey(
                        name: "FK_JournalLine_Account_TenantId_AccountId",
                        columns: x => new { x.TenantId, x.AccountId },
                        principalSchema: "Ledger",
                        principalTable: "Account",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_JournalLine_Fund_TenantId_FundId",
                        columns: x => new { x.TenantId, x.FundId },
                        principalSchema: "Ledger",
                        principalTable: "Fund",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_JournalLine_JournalEntry_TenantId_JournalEntryId",
                        columns: x => new { x.TenantId, x.JournalEntryId },
                        principalSchema: "Ledger",
                        principalTable: "JournalEntry",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_JournalLine_ManagementTerm_TenantId_ManagementTermId",
                        columns: x => new { x.TenantId, x.ManagementTermId },
                        principalSchema: "Access",
                        principalTable: "ManagementTerm",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_JournalLine_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_JournalLine_Tenure_TenantId_TenureId",
                        columns: x => new { x.TenantId, x.TenureId },
                        principalSchema: "People",
                        principalTable: "Tenure",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Building_FiscalYearStartDay",
                schema: "Building",
                table: "Building",
                sql: "\"FiscalYearStartDay\" BETWEEN 1 AND 29");

            migrationBuilder.CreateIndex(
                name: "IX_Account_Code",
                schema: "Ledger",
                table: "Account",
                columns: new[] { "TenantId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EntryNumberCounter_TenantId_FiscalYearId",
                schema: "Ledger",
                table: "EntryNumberCounter",
                columns: new[] { "TenantId", "FiscalYearId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FiscalYear_ClosedByUserId",
                schema: "Ledger",
                table: "FiscalYear",
                column: "ClosedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_FiscalYear_TenantId_StartDate",
                schema: "Ledger",
                table: "FiscalYear",
                columns: new[] { "TenantId", "StartDate" });

            migrationBuilder.CreateIndex(
                name: "IX_Fund_Code",
                schema: "Ledger",
                table: "Fund",
                columns: new[] { "TenantId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_JournalEntry_Number",
                schema: "Ledger",
                table: "JournalEntry",
                columns: new[] { "TenantId", "FiscalYearId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_JournalEntry_PostedByUserId",
                schema: "Ledger",
                table: "JournalEntry",
                column: "PostedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_JournalEntry_ReversesEntryId",
                schema: "Ledger",
                table: "JournalEntry",
                columns: new[] { "TenantId", "ReversesEntryId" },
                unique: true,
                filter: "\"ReversesEntryId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_JournalEntry_TenantId_EntryDate",
                schema: "Ledger",
                table: "JournalEntry",
                columns: new[] { "TenantId", "EntryDate" });

            migrationBuilder.CreateIndex(
                name: "IX_JournalEntry_TenantId_ManagementTermId",
                schema: "Ledger",
                table: "JournalEntry",
                columns: new[] { "TenantId", "ManagementTermId" });

            migrationBuilder.CreateIndex(
                name: "IX_JournalLine_TenantId_AccountId_FundId",
                schema: "Ledger",
                table: "JournalLine",
                columns: new[] { "TenantId", "AccountId", "FundId" })
                .Annotation("Npgsql:IndexInclude", new[] { "Debit", "Credit", "JournalEntryId" });

            migrationBuilder.CreateIndex(
                name: "IX_JournalLine_TenantId_FundId",
                schema: "Ledger",
                table: "JournalLine",
                columns: new[] { "TenantId", "FundId" });

            migrationBuilder.CreateIndex(
                name: "IX_JournalLine_TenantId_JournalEntryId",
                schema: "Ledger",
                table: "JournalLine",
                columns: new[] { "TenantId", "JournalEntryId" });

            migrationBuilder.CreateIndex(
                name: "IX_JournalLine_TenantId_ManagementTermId",
                schema: "Ledger",
                table: "JournalLine",
                columns: new[] { "TenantId", "ManagementTermId" });

            migrationBuilder.CreateIndex(
                name: "IX_JournalLine_TenantId_TenureId",
                schema: "Ledger",
                table: "JournalLine",
                columns: new[] { "TenantId", "TenureId" });

            migrationBuilder.Sql(LedgerSql.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EntryNumberCounter",
                schema: "Ledger");

            migrationBuilder.DropTable(
                name: "JournalLine",
                schema: "Ledger");

            migrationBuilder.DropTable(
                name: "Account",
                schema: "Ledger");

            migrationBuilder.DropTable(
                name: "Fund",
                schema: "Ledger");

            migrationBuilder.DropTable(
                name: "JournalEntry",
                schema: "Ledger");

            migrationBuilder.DropTable(
                name: "FiscalYear",
                schema: "Ledger");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Building_FiscalYearStartDay",
                schema: "Building",
                table: "Building");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Building_FiscalYearStartDay",
                schema: "Building",
                table: "Building",
                sql: "\"FiscalYearStartDay\" BETWEEN 1 AND 31");

            migrationBuilder.Sql(LedgerSql.Down);
        }
    }
}
