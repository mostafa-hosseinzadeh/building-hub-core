using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace BuildingHub.Infrastructure.Migrations.PostgreSql.Migrations
{
    /// <inheritdoc />
    public partial class RulesAndDecisions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "Rules");

            migrationBuilder.CreateTable(
                name: "Decision",
                schema: "Rules",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    DecisionDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Source = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Notes = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Decision", x => x.Id);
                    table.UniqueConstraint("AK_Decision_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_Decision_Source", "\"Source\" IN ('BuildingMeeting', 'Manager')");
                    table.ForeignKey(
                        name: "FK_Decision_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Rule",
                schema: "Rules",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    NameFa = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    NameEn = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Category = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    LastVersionNumber = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Rule", x => x.Id);
                    table.UniqueConstraint("AK_Rule_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_Rule_Category", "\"Category\" IN ('Financial', 'NonFinancial')");
                    table.ForeignKey(
                        name: "FK_Rule_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DecisionFile",
                schema: "Rules",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    DecisionId = table.Column<long>(type: "bigint", nullable: false),
                    FileId = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DecisionFile", x => x.Id);
                    table.UniqueConstraint("AK_DecisionFile_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_DecisionFile_Decision_TenantId_DecisionId",
                        columns: x => new { x.TenantId, x.DecisionId },
                        principalSchema: "Rules",
                        principalTable: "Decision",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DecisionFile_StoredFile_FileId",
                        column: x => x.FileId,
                        principalSchema: "Files",
                        principalTable: "StoredFile",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DecisionFile_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RuleVersion",
                schema: "Rules",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    RuleId = table.Column<long>(type: "bigint", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    DecisionId = table.Column<long>(type: "bigint", nullable: false),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    EffectiveTo = table.Column<DateOnly>(type: "date", nullable: true),
                    DecidedTo = table.Column<DateOnly>(type: "date", nullable: true),
                    EndDecisionId = table.Column<long>(type: "bigint", nullable: true),
                    TextFa = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    TextEn = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    InUseThrough = table.Column<DateOnly>(type: "date", nullable: true),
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
                    table.PrimaryKey("PK_RuleVersion", x => x.Id);
                    table.UniqueConstraint("AK_RuleVersion_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_RuleVersion_BufferPercent", "\"BufferPercent\" BETWEEN 0 AND 10");
                    table.CheckConstraint("CK_RuleVersion_Dates", "\"EffectiveTo\" IS NULL OR \"EffectiveTo\" >= \"EffectiveFrom\"");
                    table.CheckConstraint("CK_RuleVersion_DecidedTo", "(\"DecidedTo\" IS NULL AND \"EndDecisionId\" IS NULL) OR (\"DecidedTo\" IS NOT NULL AND \"EffectiveTo\" IS NOT NULL AND \"EffectiveTo\" <= \"DecidedTo\")");
                    table.CheckConstraint("CK_RuleVersion_InUseThrough", "\"InUseThrough\" IS NULL OR (\"InUseThrough\" >= \"EffectiveFrom\" AND (\"EffectiveTo\" IS NULL OR \"InUseThrough\" <= \"EffectiveTo\"))");
                    table.CheckConstraint("CK_RuleVersion_Proration", "\"Proration\" IN ('DayBased', 'PeriodEnd')");
                    table.CheckConstraint("CK_RuleVersion_RoundingUnit", "\"RoundingUnit\" IN (0, 1000, 10000, 100000)");
                    table.CheckConstraint("CK_RuleVersion_Settings", "(\"SplitMethod\" IS NULL AND \"Vacancy\" IS NULL AND \"VacancyPercent\" IS NULL AND \"Proration\" IS NULL AND \"RoundingUnit\" IS NULL AND \"BufferPercent\" IS NULL) OR (\"SplitMethod\" IS NOT NULL AND \"Vacancy\" IS NOT NULL AND \"Proration\" IS NOT NULL AND \"RoundingUnit\" IS NOT NULL AND \"BufferPercent\" IS NOT NULL)");
                    table.CheckConstraint("CK_RuleVersion_SplitMethod", "\"SplitMethod\" IN ('Equal', 'Area', 'Residents', 'Ratio', 'Fixed', 'ManualList')");
                    table.CheckConstraint("CK_RuleVersion_Vacancy", "\"Vacancy\" IN ('Full', 'Percentage', 'None')");
                    table.CheckConstraint("CK_RuleVersion_VacancyPercent", "(\"Vacancy\" = 'Percentage' AND \"VacancyPercent\" IS NOT NULL AND \"VacancyPercent\" > 0 AND \"VacancyPercent\" < 100) OR ((\"Vacancy\" IS NULL OR \"Vacancy\" <> 'Percentage') AND \"VacancyPercent\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_RuleVersion_Decision_TenantId_DecisionId",
                        columns: x => new { x.TenantId, x.DecisionId },
                        principalSchema: "Rules",
                        principalTable: "Decision",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RuleVersion_Decision_TenantId_EndDecisionId",
                        columns: x => new { x.TenantId, x.EndDecisionId },
                        principalSchema: "Rules",
                        principalTable: "Decision",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RuleVersion_Rule_TenantId_RuleId",
                        columns: x => new { x.TenantId, x.RuleId },
                        principalSchema: "Rules",
                        principalTable: "Rule",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RuleVersion_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Decision_TenantId_DecisionDate",
                schema: "Rules",
                table: "Decision",
                columns: new[] { "TenantId", "DecisionDate" });

            migrationBuilder.CreateIndex(
                name: "IX_DecisionFile_FileId",
                schema: "Rules",
                table: "DecisionFile",
                column: "FileId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DecisionFile_TenantId_DecisionId",
                schema: "Rules",
                table: "DecisionFile",
                columns: new[] { "TenantId", "DecisionId" });

            migrationBuilder.CreateIndex(
                name: "IX_RuleVersion_Number",
                schema: "Rules",
                table: "RuleVersion",
                columns: new[] { "TenantId", "RuleId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RuleVersion_TenantId_DecisionId",
                schema: "Rules",
                table: "RuleVersion",
                columns: new[] { "TenantId", "DecisionId" });

            migrationBuilder.CreateIndex(
                name: "IX_RuleVersion_TenantId_EndDecisionId",
                schema: "Rules",
                table: "RuleVersion",
                columns: new[] { "TenantId", "EndDecisionId" });

            migrationBuilder.Sql(RulesSql.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DecisionFile",
                schema: "Rules");

            migrationBuilder.DropTable(
                name: "RuleVersion",
                schema: "Rules");

            migrationBuilder.DropTable(
                name: "Decision",
                schema: "Rules");

            migrationBuilder.DropTable(
                name: "Rule",
                schema: "Rules");
        }
    }
}
