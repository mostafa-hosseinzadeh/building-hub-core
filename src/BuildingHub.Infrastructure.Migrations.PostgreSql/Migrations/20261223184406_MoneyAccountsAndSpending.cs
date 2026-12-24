using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace BuildingHub.Infrastructure.Migrations.PostgreSql.Migrations
{
    /// <inheritdoc />
    public partial class MoneyAccountsAndSpending : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_JournalEntry_Kind",
                schema: "Ledger",
                table: "JournalEntry");

            migrationBuilder.EnsureSchema(
                name: "Treasury");

            migrationBuilder.EnsureSchema(
                name: "Charges");

            migrationBuilder.AddColumn<long>(
                name: "MoneyAccountId",
                schema: "Ledger",
                table: "JournalLine",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "WarnMissingAttachments",
                schema: "Building",
                table: "Building",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.CreateTable(
                name: "Bank",
                schema: "Treasury",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    NameFa = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    NameEn = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    MaxReserve = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Bank", x => x.Id);
                    table.CheckConstraint("CK_Bank_MaxReserve", "\"MaxReserve\" >= 0");
                });

            migrationBuilder.CreateTable(
                name: "CostCategory",
                schema: "Charges",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    NameFa = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    NameEn = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Payer = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Fund = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    IncomeAccountId = table.Column<long>(type: "bigint", nullable: true),
                    ExpenseAccountId = table.Column<long>(type: "bigint", nullable: true),
                    Vacancy = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    VacancyPercent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CostCategory", x => x.Id);
                    table.UniqueConstraint("AK_CostCategory_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_CostCategory_Accounts", "\"IncomeAccountId\" IS NOT NULL OR \"ExpenseAccountId\" IS NOT NULL");
                    table.CheckConstraint("CK_CostCategory_Fund", "\"Fund\" IN ('Owner', 'ResidentOperating', 'Reserve', 'ShortfallCoverage')");
                    table.CheckConstraint("CK_CostCategory_Payer", "\"Payer\" IN ('Resident', 'Owner')");
                    table.CheckConstraint("CK_CostCategory_Vacancy", "\"Vacancy\" IN ('Full', 'Percentage', 'None')");
                    table.CheckConstraint("CK_CostCategory_VacancyPercent", "(\"Vacancy\" = 'Percentage' AND \"VacancyPercent\" IS NOT NULL AND \"VacancyPercent\" > 0 AND \"VacancyPercent\" < 100) OR (\"Vacancy\" <> 'Percentage' AND \"VacancyPercent\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_CostCategory_Account_TenantId_ExpenseAccountId",
                        columns: x => new { x.TenantId, x.ExpenseAccountId },
                        principalSchema: "Ledger",
                        principalTable: "Account",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CostCategory_Account_TenantId_IncomeAccountId",
                        columns: x => new { x.TenantId, x.IncomeAccountId },
                        principalSchema: "Ledger",
                        principalTable: "Account",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CostCategory_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "OtherIncome",
                schema: "Treasury",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    AccountId = table.Column<long>(type: "bigint", nullable: false),
                    Fund = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    BlockId = table.Column<long>(type: "bigint", nullable: true),
                    Amount = table.Column<long>(type: "bigint", nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    ReceivedIn = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    JournalEntryId = table.Column<long>(type: "bigint", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OtherIncome", x => x.Id);
                    table.UniqueConstraint("AK_OtherIncome_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_OtherIncome_Amount", "\"Amount\" > 0");
                    table.CheckConstraint("CK_OtherIncome_Fund", "\"Fund\" IN ('Owner', 'ResidentOperating', 'Reserve', 'ShortfallCoverage')");
                    table.CheckConstraint("CK_OtherIncome_ReceivedIn", "\"ReceivedIn\" IN ('Bank', 'CashBox')");
                    table.ForeignKey(
                        name: "FK_OtherIncome_Account_TenantId_AccountId",
                        columns: x => new { x.TenantId, x.AccountId },
                        principalSchema: "Ledger",
                        principalTable: "Account",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OtherIncome_Block_TenantId_BlockId",
                        columns: x => new { x.TenantId, x.BlockId },
                        principalSchema: "Building",
                        principalTable: "Block",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OtherIncome_JournalEntry_TenantId_JournalEntryId",
                        columns: x => new { x.TenantId, x.JournalEntryId },
                        principalSchema: "Ledger",
                        principalTable: "JournalEntry",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OtherIncome_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PaidTo",
                schema: "Treasury",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    Kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    LookupKey = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Value = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    IsEncrypted = table.Column<bool>(type: "boolean", nullable: false),
                    Last4 = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    BankName = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    HolderName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaidTo", x => x.Id);
                    table.UniqueConstraint("AK_PaidTo_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_PaidTo_Kind", "\"Kind\" IN ('Iban', 'Card', 'Account')");
                    table.ForeignKey(
                        name: "FK_PaidTo_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Transfer",
                schema: "Treasury",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    Kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Amount = table.Column<long>(type: "bigint", nullable: false),
                    DecisionId = table.Column<long>(type: "bigint", nullable: true),
                    JournalEntryId = table.Column<long>(type: "bigint", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Transfer", x => x.Id);
                    table.UniqueConstraint("AK_Transfer_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_Transfer_Amount", "\"Amount\" > 0 OR \"Kind\" = 'AccountReplacement'");
                    table.CheckConstraint("CK_Transfer_Decision", "(\"Kind\" = 'BetweenFunds' AND \"DecisionId\" IS NOT NULL) OR (\"Kind\" <> 'BetweenFunds' AND \"DecisionId\" IS NULL)");
                    table.CheckConstraint("CK_Transfer_Kind", "\"Kind\" IN ('CashDeposit', 'BetweenFunds', 'AccountReplacement')");
                    table.ForeignKey(
                        name: "FK_Transfer_Decision_TenantId_DecisionId",
                        columns: x => new { x.TenantId, x.DecisionId },
                        principalSchema: "Rules",
                        principalTable: "Decision",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Transfer_JournalEntry_TenantId_JournalEntryId",
                        columns: x => new { x.TenantId, x.JournalEntryId },
                        principalSchema: "Ledger",
                        principalTable: "JournalEntry",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Transfer_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MoneyAccount",
                schema: "Treasury",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    Kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    BankId = table.Column<long>(type: "bigint", nullable: true),
                    BranchName = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    BranchCode = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    HolderNames = table.Column<string>(type: "character varying(504)", maxLength: 504, nullable: false),
                    Reserve = table.Column<long>(type: "bigint", nullable: false),
                    OpeningBankBalance = table.Column<long>(type: "bigint", nullable: false),
                    OpeningPersonalBalance = table.Column<long>(type: "bigint", nullable: false),
                    ActiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    ActiveTo = table.Column<DateOnly>(type: "date", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MoneyAccount", x => x.Id);
                    table.UniqueConstraint("AK_MoneyAccount_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_MoneyAccount_Bank", "(\"Kind\" = 'Bank' AND \"BankId\" IS NOT NULL) OR (\"Kind\" = 'CashBox' AND \"BankId\" IS NULL AND \"ActiveTo\" IS NULL)");
                    table.CheckConstraint("CK_MoneyAccount_Dates", "\"ActiveTo\" IS NULL OR \"ActiveTo\" >= \"ActiveFrom\"");
                    table.CheckConstraint("CK_MoneyAccount_Kind", "\"Kind\" IN ('Bank', 'CashBox')");
                    table.CheckConstraint("CK_MoneyAccount_Reserve", "\"Reserve\" >= 0");
                    table.ForeignKey(
                        name: "FK_MoneyAccount_Bank_BankId",
                        column: x => x.BankId,
                        principalSchema: "Treasury",
                        principalTable: "Bank",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MoneyAccount_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "OtherIncomeFile",
                schema: "Treasury",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    OtherIncomeId = table.Column<long>(type: "bigint", nullable: false),
                    FileId = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OtherIncomeFile", x => x.Id);
                    table.UniqueConstraint("AK_OtherIncomeFile_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_OtherIncomeFile_OtherIncome_TenantId_OtherIncomeId",
                        columns: x => new { x.TenantId, x.OtherIncomeId },
                        principalSchema: "Treasury",
                        principalTable: "OtherIncome",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OtherIncomeFile_StoredFile_FileId",
                        column: x => x.FileId,
                        principalSchema: "Files",
                        principalTable: "StoredFile",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OtherIncomeFile_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Expense",
                schema: "Treasury",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    CategoryId = table.Column<long>(type: "bigint", nullable: false),
                    Fund = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    BlockId = table.Column<long>(type: "bigint", nullable: true),
                    Amount = table.Column<long>(type: "bigint", nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    PaidFrom = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ProviderId = table.Column<long>(type: "bigint", nullable: true),
                    PayeeName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    PaidToId = table.Column<long>(type: "bigint", nullable: true),
                    JournalEntryId = table.Column<long>(type: "bigint", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Expense", x => x.Id);
                    table.UniqueConstraint("AK_Expense_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_Expense_Amount", "\"Amount\" > 0");
                    table.CheckConstraint("CK_Expense_Fund", "\"Fund\" IN ('Owner', 'ResidentOperating', 'Reserve', 'ShortfallCoverage')");
                    table.CheckConstraint("CK_Expense_PaidFrom", "\"PaidFrom\" IN ('Bank', 'CashBox', 'Manager')");
                    table.CheckConstraint("CK_Expense_Payee", "(\"ProviderId\" IS NULL AND \"PayeeName\" IS NOT NULL AND \"PaidToId\" IS NULL) OR (\"ProviderId\" IS NOT NULL AND \"PayeeName\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_Expense_Block_TenantId_BlockId",
                        columns: x => new { x.TenantId, x.BlockId },
                        principalSchema: "Building",
                        principalTable: "Block",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Expense_BuildingParty_TenantId_ProviderId",
                        columns: x => new { x.TenantId, x.ProviderId },
                        principalSchema: "People",
                        principalTable: "BuildingParty",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Expense_CostCategory_TenantId_CategoryId",
                        columns: x => new { x.TenantId, x.CategoryId },
                        principalSchema: "Charges",
                        principalTable: "CostCategory",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Expense_JournalEntry_TenantId_JournalEntryId",
                        columns: x => new { x.TenantId, x.JournalEntryId },
                        principalSchema: "Ledger",
                        principalTable: "JournalEntry",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Expense_PaidTo_TenantId_PaidToId",
                        columns: x => new { x.TenantId, x.PaidToId },
                        principalSchema: "Treasury",
                        principalTable: "PaidTo",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Expense_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ManagerReimbursement",
                schema: "Treasury",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    ManagementTermId = table.Column<long>(type: "bigint", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Amount = table.Column<long>(type: "bigint", nullable: false),
                    PaidFrom = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    PaidToId = table.Column<long>(type: "bigint", nullable: true),
                    JournalEntryId = table.Column<long>(type: "bigint", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ManagerReimbursement", x => x.Id);
                    table.UniqueConstraint("AK_ManagerReimbursement_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_ManagerReimbursement_Amount", "\"Amount\" > 0");
                    table.CheckConstraint("CK_ManagerReimbursement_PaidFrom", "\"PaidFrom\" IN ('Bank', 'CashBox')");
                    table.CheckConstraint("CK_ManagerReimbursement_PaidTo", "(\"PaidFrom\" = 'Bank' AND \"PaidToId\" IS NOT NULL) OR (\"PaidFrom\" = 'CashBox' AND \"PaidToId\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_ManagerReimbursement_JournalEntry_TenantId_JournalEntryId",
                        columns: x => new { x.TenantId, x.JournalEntryId },
                        principalSchema: "Ledger",
                        principalTable: "JournalEntry",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ManagerReimbursement_ManagementTerm_TenantId_ManagementTerm~",
                        columns: x => new { x.TenantId, x.ManagementTermId },
                        principalSchema: "Access",
                        principalTable: "ManagementTerm",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ManagerReimbursement_PaidTo_TenantId_PaidToId",
                        columns: x => new { x.TenantId, x.PaidToId },
                        principalSchema: "Treasury",
                        principalTable: "PaidTo",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ManagerReimbursement_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MoneyAccountNumber",
                schema: "Treasury",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    MoneyAccountId = table.Column<long>(type: "bigint", nullable: false),
                    Kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    LookupKey = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Value = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    IsEncrypted = table.Column<bool>(type: "boolean", nullable: false),
                    Last4 = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MoneyAccountNumber", x => x.Id);
                    table.UniqueConstraint("AK_MoneyAccountNumber_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_MoneyAccountNumber_Kind", "\"Kind\" IN ('Iban', 'Card', 'Account')");
                    table.ForeignKey(
                        name: "FK_MoneyAccountNumber_MoneyAccount_TenantId_MoneyAccountId",
                        columns: x => new { x.TenantId, x.MoneyAccountId },
                        principalSchema: "Treasury",
                        principalTable: "MoneyAccount",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MoneyAccountNumber_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ExpenseFile",
                schema: "Treasury",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    ExpenseId = table.Column<long>(type: "bigint", nullable: false),
                    FileId = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExpenseFile", x => x.Id);
                    table.UniqueConstraint("AK_ExpenseFile_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_ExpenseFile_Expense_TenantId_ExpenseId",
                        columns: x => new { x.TenantId, x.ExpenseId },
                        principalSchema: "Treasury",
                        principalTable: "Expense",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ExpenseFile_StoredFile_FileId",
                        column: x => x.FileId,
                        principalSchema: "Files",
                        principalTable: "StoredFile",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ExpenseFile_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_JournalLine_TenantId_MoneyAccountId",
                schema: "Ledger",
                table: "JournalLine",
                columns: new[] { "TenantId", "MoneyAccountId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_JournalEntry_Kind",
                schema: "Ledger",
                table: "JournalEntry",
                sql: "\"Kind\" IN ('Charge', 'Payment', 'Expense', 'CashDeposit', 'Adjusting', 'Reversal', 'YearClose', 'OtherIncome', 'Reimbursement', 'FundTransfer', 'AccountTransfer')");

            migrationBuilder.CreateIndex(
                name: "IX_Bank_NameEn",
                schema: "Treasury",
                table: "Bank",
                column: "NameEn",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Bank_NameFa",
                schema: "Treasury",
                table: "Bank",
                column: "NameFa",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CostCategory_NameEn",
                schema: "Charges",
                table: "CostCategory",
                columns: new[] { "TenantId", "NameEn" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CostCategory_NameFa",
                schema: "Charges",
                table: "CostCategory",
                columns: new[] { "TenantId", "NameFa" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CostCategory_TenantId_ExpenseAccountId",
                schema: "Charges",
                table: "CostCategory",
                columns: new[] { "TenantId", "ExpenseAccountId" });

            migrationBuilder.CreateIndex(
                name: "IX_CostCategory_TenantId_IncomeAccountId",
                schema: "Charges",
                table: "CostCategory",
                columns: new[] { "TenantId", "IncomeAccountId" });

            migrationBuilder.CreateIndex(
                name: "IX_Expense_JournalEntryId",
                schema: "Treasury",
                table: "Expense",
                columns: new[] { "TenantId", "JournalEntryId" },
                unique: true,
                filter: "\"JournalEntryId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Expense_TenantId_BlockId",
                schema: "Treasury",
                table: "Expense",
                columns: new[] { "TenantId", "BlockId" });

            migrationBuilder.CreateIndex(
                name: "IX_Expense_TenantId_CategoryId",
                schema: "Treasury",
                table: "Expense",
                columns: new[] { "TenantId", "CategoryId" });

            migrationBuilder.CreateIndex(
                name: "IX_Expense_TenantId_Date",
                schema: "Treasury",
                table: "Expense",
                columns: new[] { "TenantId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_Expense_TenantId_PaidToId",
                schema: "Treasury",
                table: "Expense",
                columns: new[] { "TenantId", "PaidToId" });

            migrationBuilder.CreateIndex(
                name: "IX_Expense_TenantId_ProviderId",
                schema: "Treasury",
                table: "Expense",
                columns: new[] { "TenantId", "ProviderId" });

            migrationBuilder.CreateIndex(
                name: "IX_ExpenseFile_FileId",
                schema: "Treasury",
                table: "ExpenseFile",
                column: "FileId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ExpenseFile_TenantId_ExpenseId",
                schema: "Treasury",
                table: "ExpenseFile",
                columns: new[] { "TenantId", "ExpenseId" });

            migrationBuilder.CreateIndex(
                name: "IX_ManagerReimbursement_JournalEntryId",
                schema: "Treasury",
                table: "ManagerReimbursement",
                columns: new[] { "TenantId", "JournalEntryId" },
                unique: true,
                filter: "\"JournalEntryId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ManagerReimbursement_TenantId_ManagementTermId",
                schema: "Treasury",
                table: "ManagerReimbursement",
                columns: new[] { "TenantId", "ManagementTermId" });

            migrationBuilder.CreateIndex(
                name: "IX_ManagerReimbursement_TenantId_PaidToId",
                schema: "Treasury",
                table: "ManagerReimbursement",
                columns: new[] { "TenantId", "PaidToId" });

            migrationBuilder.CreateIndex(
                name: "IX_MoneyAccount_BankId",
                schema: "Treasury",
                table: "MoneyAccount",
                column: "BankId");

            migrationBuilder.CreateIndex(
                name: "IX_MoneyAccount_Open",
                schema: "Treasury",
                table: "MoneyAccount",
                columns: new[] { "TenantId", "Kind" },
                unique: true,
                filter: "\"ActiveTo\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MoneyAccountNumber_Kind",
                schema: "Treasury",
                table: "MoneyAccountNumber",
                columns: new[] { "TenantId", "MoneyAccountId", "Kind" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OtherIncome_JournalEntryId",
                schema: "Treasury",
                table: "OtherIncome",
                columns: new[] { "TenantId", "JournalEntryId" },
                unique: true,
                filter: "\"JournalEntryId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_OtherIncome_TenantId_AccountId",
                schema: "Treasury",
                table: "OtherIncome",
                columns: new[] { "TenantId", "AccountId" });

            migrationBuilder.CreateIndex(
                name: "IX_OtherIncome_TenantId_BlockId",
                schema: "Treasury",
                table: "OtherIncome",
                columns: new[] { "TenantId", "BlockId" });

            migrationBuilder.CreateIndex(
                name: "IX_OtherIncome_TenantId_Date",
                schema: "Treasury",
                table: "OtherIncome",
                columns: new[] { "TenantId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_OtherIncomeFile_FileId",
                schema: "Treasury",
                table: "OtherIncomeFile",
                column: "FileId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OtherIncomeFile_TenantId_OtherIncomeId",
                schema: "Treasury",
                table: "OtherIncomeFile",
                columns: new[] { "TenantId", "OtherIncomeId" });

            migrationBuilder.CreateIndex(
                name: "IX_Transfer_JournalEntryId",
                schema: "Treasury",
                table: "Transfer",
                columns: new[] { "TenantId", "JournalEntryId" },
                unique: true,
                filter: "\"JournalEntryId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Transfer_TenantId_DecisionId",
                schema: "Treasury",
                table: "Transfer",
                columns: new[] { "TenantId", "DecisionId" });

            migrationBuilder.AddForeignKey(
                name: "FK_JournalLine_MoneyAccount_TenantId_MoneyAccountId",
                schema: "Ledger",
                table: "JournalLine",
                columns: new[] { "TenantId", "MoneyAccountId" },
                principalSchema: "Treasury",
                principalTable: "MoneyAccount",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            // The banks on the central bank's list of licensed banks and credit institutions, without the central bank
            // itself (R-0029 FR-2; https://www.cbi.ir/BanksInstitutions/BankInstitute.aspx, read 2026-12-23).
            var added = new DateTimeOffset(2026, 12, 23, 0, 0, 0, TimeSpan.Zero);
            migrationBuilder.InsertData(
                schema: "Treasury",
                table: "Bank",
                columns: new[] { "NameFa", "NameEn", "MaxReserve", "CreatedAt" },
                values: new object[,]
                {
                    { "بانک اقتصاد نوین", "EN Bank", 1000000L, added },
                    { "بانک ایران زمین", "Iran Zamin Bank", 1000000L, added },
                    { "بانک پارسیان", "Parsian Bank", 1000000L, added },
                    { "بانک پاسارگاد", "Bank Pasargad", 1000000L, added },
                    { "بانک تجارت", "Tejarat Bank", 1000000L, added },
                    { "بانک تجارتی ایران و اروپا", "Iran-Europe Commercial Bank", 1000000L, added },
                    { "بانک توسعه تعاون", "Cooperative Development Bank", 1000000L, added },
                    { "بانک توسعه صادرات ایران", "Export Development Bank of Iran", 1000000L, added },
                    { "بانک خاورمیانه", "Middle East Bank", 1000000L, added },
                    { "بانک دی", "Bank Day", 1000000L, added },
                    { "بانک رفاه کارگران", "Refah Bank", 1000000L, added },
                    { "بانک سامان", "Saman Bank", 1000000L, added },
                    { "بانک سپه", "Bank Sepah", 1000000L, added },
                    { "بانک سرمایه", "Sarmayeh Bank", 1000000L, added },
                    { "بانک سینا", "Sina Bank", 1000000L, added },
                    { "بانک شهر", "Bank Shahr", 1000000L, added },
                    { "بانک صادرات ایران", "Bank Saderat Iran", 1000000L, added },
                    { "بانک صنعت و معدن", "Bank of Industry and Mine", 1000000L, added },
                    { "بانک قرض‌الحسنه رسالت", "Qarz Al-Hasaneh Resalat Bank", 1000000L, added },
                    { "بانک قرض‌الحسنه مهر ایران", "Qarz Al-Hasaneh Mehr Iran Bank", 1000000L, added },
                    { "بانک کارآفرین", "Karafarin Bank", 1000000L, added },
                    { "بانک کشاورزی", "Bank Keshavarzi", 1000000L, added },
                    { "بانک گردشگری", "Tourism Bank", 1000000L, added },
                    { "بانک مسکن", "Bank Maskan", 1000000L, added },
                    { "بانک مشترک ایران - ونزوئلا", "Iran-Venezuela Bank", 1000000L, added },
                    { "بانک ملت", "Bank Mellat", 1000000L, added },
                    { "بانک ملی ایران", "Bank Melli Iran", 1000000L, added },
                    { "پست بانک ایران", "Post Bank of Iran", 1000000L, added },
                    { "مؤسسه اعتباری غیربانکی ملل", "Melal Credit Institution", 1000000L, added },
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_JournalLine_MoneyAccount_TenantId_MoneyAccountId",
                schema: "Ledger",
                table: "JournalLine");

            migrationBuilder.DropTable(
                name: "ExpenseFile",
                schema: "Treasury");

            migrationBuilder.DropTable(
                name: "ManagerReimbursement",
                schema: "Treasury");

            migrationBuilder.DropTable(
                name: "MoneyAccountNumber",
                schema: "Treasury");

            migrationBuilder.DropTable(
                name: "OtherIncomeFile",
                schema: "Treasury");

            migrationBuilder.DropTable(
                name: "Transfer",
                schema: "Treasury");

            migrationBuilder.DropTable(
                name: "Expense",
                schema: "Treasury");

            migrationBuilder.DropTable(
                name: "MoneyAccount",
                schema: "Treasury");

            migrationBuilder.DropTable(
                name: "OtherIncome",
                schema: "Treasury");

            migrationBuilder.DropTable(
                name: "CostCategory",
                schema: "Charges");

            migrationBuilder.DropTable(
                name: "PaidTo",
                schema: "Treasury");

            migrationBuilder.DropTable(
                name: "Bank",
                schema: "Treasury");

            migrationBuilder.DropIndex(
                name: "IX_JournalLine_TenantId_MoneyAccountId",
                schema: "Ledger",
                table: "JournalLine");

            migrationBuilder.DropCheckConstraint(
                name: "CK_JournalEntry_Kind",
                schema: "Ledger",
                table: "JournalEntry");

            migrationBuilder.DropColumn(
                name: "MoneyAccountId",
                schema: "Ledger",
                table: "JournalLine");

            migrationBuilder.DropColumn(
                name: "WarnMissingAttachments",
                schema: "Building",
                table: "Building");

            migrationBuilder.AddCheckConstraint(
                name: "CK_JournalEntry_Kind",
                schema: "Ledger",
                table: "JournalEntry",
                sql: "\"Kind\" IN ('Charge', 'Payment', 'Expense', 'CashDeposit', 'Adjusting', 'Reversal', 'YearClose')");
        }
    }
}
