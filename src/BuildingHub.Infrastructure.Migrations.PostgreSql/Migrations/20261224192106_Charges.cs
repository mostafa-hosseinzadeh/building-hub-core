using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace BuildingHub.Infrastructure.Migrations.PostgreSql.Migrations
{
    /// <inheritdoc />
    public partial class Charges : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ChargeDueDays",
                schema: "Building",
                table: "Building",
                type: "integer",
                nullable: false,
                defaultValue: 10);

            migrationBuilder.CreateTable(
                name: "RecurringCharge",
                schema: "Charges",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecurringCharge", x => x.Id);
                    table.UniqueConstraint("AK_RecurringCharge_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_RecurringCharge_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ChargeBatch",
                schema: "Charges",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    PeriodFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    PeriodTo = table.Column<DateOnly>(type: "date", nullable: false),
                    State = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    RecurringChargeId = table.Column<long>(type: "bigint", nullable: true),
                    IssueDate = table.Column<DateOnly>(type: "date", nullable: true),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Total = table.Column<long>(type: "bigint", nullable: true),
                    JournalEntryId = table.Column<long>(type: "bigint", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChargeBatch", x => x.Id);
                    table.UniqueConstraint("AK_ChargeBatch_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_ChargeBatch_Issued", "(\"State\" = 'Draft' AND \"IssueDate\" IS NULL AND \"DueDate\" IS NULL AND \"Total\" IS NULL AND \"JournalEntryId\" IS NULL) OR (\"State\" <> 'Draft' AND \"IssueDate\" IS NOT NULL AND \"DueDate\" IS NOT NULL AND \"DueDate\" >= \"IssueDate\" AND \"Total\" IS NOT NULL AND \"Total\" > 0)");
                    table.CheckConstraint("CK_ChargeBatch_Period", "\"PeriodTo\" >= \"PeriodFrom\"");
                    table.CheckConstraint("CK_ChargeBatch_State", "\"State\" IN ('Draft', 'Issued', 'Reversed')");
                    table.ForeignKey(
                        name: "FK_ChargeBatch_JournalEntry_TenantId_JournalEntryId",
                        columns: x => new { x.TenantId, x.JournalEntryId },
                        principalSchema: "Ledger",
                        principalTable: "JournalEntry",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ChargeBatch_RecurringCharge_TenantId_RecurringChargeId",
                        columns: x => new { x.TenantId, x.RecurringChargeId },
                        principalSchema: "Charges",
                        principalTable: "RecurringCharge",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ChargeBatch_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ChargeLine",
                schema: "Charges",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    BatchId = table.Column<long>(type: "bigint", nullable: true),
                    RecurringChargeId = table.Column<long>(type: "bigint", nullable: true),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    CategoryId = table.Column<long>(type: "bigint", nullable: false),
                    BlockId = table.Column<long>(type: "bigint", nullable: true),
                    Amount = table.Column<long>(type: "bigint", nullable: true),
                    RuleId = table.Column<long>(type: "bigint", nullable: true),
                    RuleVersionId = table.Column<long>(type: "bigint", nullable: true),
                    ExpenseId = table.Column<long>(type: "bigint", nullable: true),
                    Note = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    BufferPercent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    Proration = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    RoundingUnit = table.Column<long>(type: "bigint", nullable: true),
                    SplitMethod = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    Vacancy = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    VacancyPercent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChargeLine", x => x.Id);
                    table.UniqueConstraint("AK_ChargeLine_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_ChargeLine_Amount", "\"Amount\" > 0");
                    table.CheckConstraint("CK_ChargeLine_BufferPercent", "\"BufferPercent\" BETWEEN 0 AND 10");
                    table.CheckConstraint("CK_ChargeLine_Owner", "(\"BatchId\" IS NULL AND \"RecurringChargeId\" IS NOT NULL) OR (\"BatchId\" IS NOT NULL AND \"RecurringChargeId\" IS NULL)");
                    table.CheckConstraint("CK_ChargeLine_Proration", "\"Proration\" IN ('DayBased', 'PeriodEnd')");
                    table.CheckConstraint("CK_ChargeLine_RoundingUnit", "\"RoundingUnit\" IN (0, 1000, 10000, 100000)");
                    table.CheckConstraint("CK_ChargeLine_Rule", "(\"RuleId\" IS NOT NULL OR \"SplitMethod\" IS NOT NULL) AND (\"RuleVersionId\" IS NULL OR (\"RuleId\" IS NOT NULL AND \"SplitMethod\" IS NOT NULL))");
                    table.CheckConstraint("CK_ChargeLine_Settings", "(\"SplitMethod\" IS NULL AND \"Vacancy\" IS NULL AND \"VacancyPercent\" IS NULL AND \"Proration\" IS NULL AND \"RoundingUnit\" IS NULL AND \"BufferPercent\" IS NULL) OR (\"SplitMethod\" IS NOT NULL AND \"Vacancy\" IS NOT NULL AND \"Proration\" IS NOT NULL AND \"RoundingUnit\" IS NOT NULL AND \"BufferPercent\" IS NOT NULL)");
                    table.CheckConstraint("CK_ChargeLine_SplitMethod", "\"SplitMethod\" IN ('Equal', 'Area', 'Residents', 'Ratio', 'Fixed', 'ManualList')");
                    table.CheckConstraint("CK_ChargeLine_Vacancy", "\"Vacancy\" IN ('Full', 'Percentage', 'None')");
                    table.CheckConstraint("CK_ChargeLine_VacancyPercent", "(\"Vacancy\" = 'Percentage' AND \"VacancyPercent\" IS NOT NULL AND \"VacancyPercent\" > 0 AND \"VacancyPercent\" < 100) OR ((\"Vacancy\" IS NULL OR \"Vacancy\" <> 'Percentage') AND \"VacancyPercent\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_ChargeLine_Block_TenantId_BlockId",
                        columns: x => new { x.TenantId, x.BlockId },
                        principalSchema: "Building",
                        principalTable: "Block",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ChargeLine_ChargeBatch_TenantId_BatchId",
                        columns: x => new { x.TenantId, x.BatchId },
                        principalSchema: "Charges",
                        principalTable: "ChargeBatch",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ChargeLine_CostCategory_TenantId_CategoryId",
                        columns: x => new { x.TenantId, x.CategoryId },
                        principalSchema: "Charges",
                        principalTable: "CostCategory",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ChargeLine_Expense_TenantId_ExpenseId",
                        columns: x => new { x.TenantId, x.ExpenseId },
                        principalSchema: "Treasury",
                        principalTable: "Expense",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ChargeLine_RecurringCharge_TenantId_RecurringChargeId",
                        columns: x => new { x.TenantId, x.RecurringChargeId },
                        principalSchema: "Charges",
                        principalTable: "RecurringCharge",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ChargeLine_RuleVersion_TenantId_RuleVersionId",
                        columns: x => new { x.TenantId, x.RuleVersionId },
                        principalSchema: "Rules",
                        principalTable: "RuleVersion",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ChargeLine_Rule_TenantId_RuleId",
                        columns: x => new { x.TenantId, x.RuleId },
                        principalSchema: "Rules",
                        principalTable: "Rule",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ChargeLine_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ChargeLineApartment",
                schema: "Charges",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    ChargeLineId = table.Column<long>(type: "bigint", nullable: false),
                    ApartmentId = table.Column<long>(type: "bigint", nullable: false),
                    Amount = table.Column<long>(type: "bigint", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChargeLineApartment", x => x.Id);
                    table.UniqueConstraint("AK_ChargeLineApartment_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_ChargeLineApartment_Amount", "\"Amount\" > 0");
                    table.ForeignKey(
                        name: "FK_ChargeLineApartment_Apartment_TenantId_ApartmentId",
                        columns: x => new { x.TenantId, x.ApartmentId },
                        principalSchema: "Building",
                        principalTable: "Apartment",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ChargeLineApartment_ChargeLine_TenantId_ChargeLineId",
                        columns: x => new { x.TenantId, x.ChargeLineId },
                        principalSchema: "Charges",
                        principalTable: "ChargeLine",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ChargeLineApartment_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ChargeLineShare",
                schema: "Charges",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    ChargeLineId = table.Column<long>(type: "bigint", nullable: false),
                    ApartmentId = table.Column<long>(type: "bigint", nullable: false),
                    TenureId = table.Column<long>(type: "bigint", nullable: false),
                    Weight = table.Column<decimal>(type: "numeric(28,8)", precision: 28, scale: 8, nullable: false),
                    Basis = table.Column<string>(type: "text", nullable: false),
                    Share = table.Column<long>(type: "bigint", nullable: false),
                    Rounding = table.Column<long>(type: "bigint", nullable: false),
                    Buffer = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChargeLineShare", x => x.Id);
                    table.UniqueConstraint("AK_ChargeLineShare_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_ChargeLineShare_Amounts", "\"Weight\" >= 0 AND \"Share\" >= 0 AND \"Rounding\" >= 0 AND \"Buffer\" >= 0");
                    table.ForeignKey(
                        name: "FK_ChargeLineShare_Apartment_TenantId_ApartmentId",
                        columns: x => new { x.TenantId, x.ApartmentId },
                        principalSchema: "Building",
                        principalTable: "Apartment",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ChargeLineShare_ChargeLine_TenantId_ChargeLineId",
                        columns: x => new { x.TenantId, x.ChargeLineId },
                        principalSchema: "Charges",
                        principalTable: "ChargeLine",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ChargeLineShare_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ChargeLineShare_Tenure_TenantId_TenureId",
                        columns: x => new { x.TenantId, x.TenureId },
                        principalSchema: "People",
                        principalTable: "Tenure",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Obligation",
                schema: "Charges",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    TenureId = table.Column<long>(type: "bigint", nullable: false),
                    ChargeLineId = table.Column<long>(type: "bigint", nullable: false),
                    Kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Fund = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Amount = table.Column<long>(type: "bigint", nullable: false),
                    PaidAmount = table.Column<long>(type: "bigint", nullable: false),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    IsCancelled = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Obligation", x => x.Id);
                    table.UniqueConstraint("AK_Obligation_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_Obligation_Amount", "\"Amount\" > 0");
                    table.CheckConstraint("CK_Obligation_Cancelled", "\"IsCancelled\" = 'false' OR \"PaidAmount\" = 0");
                    table.CheckConstraint("CK_Obligation_Fund", "\"Fund\" IN ('Owner', 'ResidentOperating', 'Reserve', 'ShortfallCoverage')");
                    table.CheckConstraint("CK_Obligation_Kind", "\"Kind\" IN ('Charge', 'Buffer')");
                    table.CheckConstraint("CK_Obligation_PaidAmount", "\"PaidAmount\" BETWEEN 0 AND \"Amount\"");
                    table.ForeignKey(
                        name: "FK_Obligation_ChargeLine_TenantId_ChargeLineId",
                        columns: x => new { x.TenantId, x.ChargeLineId },
                        principalSchema: "Charges",
                        principalTable: "ChargeLine",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Obligation_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Obligation_Tenure_TenantId_TenureId",
                        columns: x => new { x.TenantId, x.TenureId },
                        principalSchema: "People",
                        principalTable: "Tenure",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ChargeBatch_JournalEntryId",
                schema: "Charges",
                table: "ChargeBatch",
                columns: new[] { "TenantId", "JournalEntryId" },
                unique: true,
                filter: "\"JournalEntryId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ChargeBatch_TenantId_PeriodFrom",
                schema: "Charges",
                table: "ChargeBatch",
                columns: new[] { "TenantId", "PeriodFrom" });

            migrationBuilder.CreateIndex(
                name: "IX_ChargeBatch_TenantId_RecurringChargeId",
                schema: "Charges",
                table: "ChargeBatch",
                columns: new[] { "TenantId", "RecurringChargeId" });

            migrationBuilder.CreateIndex(
                name: "IX_ChargeLine_TenantId_BatchId",
                schema: "Charges",
                table: "ChargeLine",
                columns: new[] { "TenantId", "BatchId" });

            migrationBuilder.CreateIndex(
                name: "IX_ChargeLine_TenantId_BlockId",
                schema: "Charges",
                table: "ChargeLine",
                columns: new[] { "TenantId", "BlockId" });

            migrationBuilder.CreateIndex(
                name: "IX_ChargeLine_TenantId_CategoryId",
                schema: "Charges",
                table: "ChargeLine",
                columns: new[] { "TenantId", "CategoryId" });

            migrationBuilder.CreateIndex(
                name: "IX_ChargeLine_TenantId_ExpenseId",
                schema: "Charges",
                table: "ChargeLine",
                columns: new[] { "TenantId", "ExpenseId" });

            migrationBuilder.CreateIndex(
                name: "IX_ChargeLine_TenantId_RecurringChargeId",
                schema: "Charges",
                table: "ChargeLine",
                columns: new[] { "TenantId", "RecurringChargeId" });

            migrationBuilder.CreateIndex(
                name: "IX_ChargeLine_TenantId_RuleId",
                schema: "Charges",
                table: "ChargeLine",
                columns: new[] { "TenantId", "RuleId" });

            migrationBuilder.CreateIndex(
                name: "IX_ChargeLine_TenantId_RuleVersionId",
                schema: "Charges",
                table: "ChargeLine",
                columns: new[] { "TenantId", "RuleVersionId" });

            migrationBuilder.CreateIndex(
                name: "IX_ChargeLineApartment_Apartment",
                schema: "Charges",
                table: "ChargeLineApartment",
                columns: new[] { "TenantId", "ChargeLineId", "ApartmentId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ChargeLineApartment_TenantId_ApartmentId",
                schema: "Charges",
                table: "ChargeLineApartment",
                columns: new[] { "TenantId", "ApartmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_ChargeLineShare_TenantId_ApartmentId",
                schema: "Charges",
                table: "ChargeLineShare",
                columns: new[] { "TenantId", "ApartmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_ChargeLineShare_TenantId_TenureId",
                schema: "Charges",
                table: "ChargeLineShare",
                columns: new[] { "TenantId", "TenureId" });

            migrationBuilder.CreateIndex(
                name: "IX_ChargeLineShare_Tenure",
                schema: "Charges",
                table: "ChargeLineShare",
                columns: new[] { "TenantId", "ChargeLineId", "TenureId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Obligation_Line",
                schema: "Charges",
                table: "Obligation",
                columns: new[] { "TenantId", "ChargeLineId", "TenureId", "Kind" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Obligation_TenantId_DueDate",
                schema: "Charges",
                table: "Obligation",
                columns: new[] { "TenantId", "DueDate" });

            migrationBuilder.CreateIndex(
                name: "IX_Obligation_TenantId_TenureId",
                schema: "Charges",
                table: "Obligation",
                columns: new[] { "TenantId", "TenureId" });

            migrationBuilder.Sql(ChargesSql.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ChargeLineApartment",
                schema: "Charges");

            migrationBuilder.DropTable(
                name: "ChargeLineShare",
                schema: "Charges");

            migrationBuilder.DropTable(
                name: "Obligation",
                schema: "Charges");

            migrationBuilder.DropTable(
                name: "ChargeLine",
                schema: "Charges");

            migrationBuilder.DropTable(
                name: "ChargeBatch",
                schema: "Charges");

            migrationBuilder.DropTable(
                name: "RecurringCharge",
                schema: "Charges");

            migrationBuilder.DropColumn(
                name: "ChargeDueDays",
                schema: "Building",
                table: "Building");

            migrationBuilder.Sql(ChargesSql.Down);
        }
    }
}
