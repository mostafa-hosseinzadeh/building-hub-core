using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace BuildingHub.Infrastructure.Migrations.PostgreSql.Migrations
{
    /// <inheritdoc />
    public partial class ServiceProviders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Address",
                schema: "People",
                table: "BuildingParty",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Phone",
                schema: "People",
                table: "BuildingParty",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SearchName",
                schema: "People",
                table: "BuildingParty",
                type: "character varying(101)",
                maxLength: 101,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "PartyContact",
                schema: "People",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    PartyId = table.Column<long>(type: "bigint", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Role = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    Phone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PartyContact", x => x.Id);
                    table.UniqueConstraint("AK_PartyContact_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_PartyContact_BuildingParty_TenantId_PartyId",
                        columns: x => new { x.TenantId, x.PartyId },
                        principalSchema: "People",
                        principalTable: "BuildingParty",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PartyContact_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PaymentDetail",
                schema: "People",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    PartyId = table.Column<long>(type: "bigint", nullable: true),
                    ManagementTermId = table.Column<long>(type: "bigint", nullable: true),
                    Kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    LookupKey = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Value = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    IsEncrypted = table.Column<bool>(type: "boolean", nullable: false),
                    Last4 = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    BankName = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    HolderName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    IsDefault = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentDetail", x => x.Id);
                    table.UniqueConstraint("AK_PaymentDetail_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_PaymentDetail_BankName", "(\"Kind\" = 'Account' AND \"BankName\" IS NOT NULL) OR (\"Kind\" <> 'Account' AND \"BankName\" IS NULL)");
                    table.CheckConstraint("CK_PaymentDetail_Kind", "\"Kind\" IN ('Iban', 'Card', 'Account')");
                    table.CheckConstraint("CK_PaymentDetail_Owner", "(\"PartyId\" IS NULL AND \"ManagementTermId\" IS NOT NULL) OR (\"PartyId\" IS NOT NULL AND \"ManagementTermId\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_PaymentDetail_BuildingParty_TenantId_PartyId",
                        columns: x => new { x.TenantId, x.PartyId },
                        principalSchema: "People",
                        principalTable: "BuildingParty",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PaymentDetail_ManagementTerm_TenantId_ManagementTermId",
                        columns: x => new { x.TenantId, x.ManagementTermId },
                        principalSchema: "Access",
                        principalTable: "ManagementTerm",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PaymentDetail_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ServiceCategory",
                schema: "People",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    NameFa = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    NameEn = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ServiceCategory", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PartyServiceCategory",
                schema: "People",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<long>(type: "bigint", nullable: false),
                    PartyId = table.Column<long>(type: "bigint", nullable: false),
                    CategoryId = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PartyServiceCategory", x => x.Id);
                    table.UniqueConstraint("AK_PartyServiceCategory_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_PartyServiceCategory_BuildingParty_TenantId_PartyId",
                        columns: x => new { x.TenantId, x.PartyId },
                        principalSchema: "People",
                        principalTable: "BuildingParty",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PartyServiceCategory_ServiceCategory_CategoryId",
                        column: x => x.CategoryId,
                        principalSchema: "People",
                        principalTable: "ServiceCategory",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PartyServiceCategory_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "Tenancy",
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PartyContact_TenantId_PartyId",
                schema: "People",
                table: "PartyContact",
                columns: new[] { "TenantId", "PartyId" });

            migrationBuilder.CreateIndex(
                name: "IX_PartyServiceCategory_CategoryId",
                schema: "People",
                table: "PartyServiceCategory",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_PartyServiceCategory_PartyId_CategoryId",
                schema: "People",
                table: "PartyServiceCategory",
                columns: new[] { "TenantId", "PartyId", "CategoryId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PaymentDetail_Default_ManagementTermId",
                schema: "People",
                table: "PaymentDetail",
                columns: new[] { "TenantId", "ManagementTermId" },
                unique: true,
                filter: "\"IsDefault\" AND \"ManagementTermId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentDetail_Default_PartyId",
                schema: "People",
                table: "PaymentDetail",
                columns: new[] { "TenantId", "PartyId" },
                unique: true,
                filter: "\"IsDefault\" AND \"PartyId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentDetail_LookupKey",
                schema: "People",
                table: "PaymentDetail",
                columns: new[] { "TenantId", "LookupKey" });

            migrationBuilder.CreateIndex(
                name: "IX_ServiceCategory_NameEn",
                schema: "People",
                table: "ServiceCategory",
                column: "NameEn",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ServiceCategory_NameFa",
                schema: "People",
                table: "ServiceCategory",
                column: "NameFa",
                unique: true);

            // The first service categories (R-0027 FR-1); the administrator adds more.
            var added = new DateTimeOffset(2026, 12, 23, 0, 0, 0, TimeSpan.Zero);
            migrationBuilder.InsertData(
                schema: "People",
                table: "ServiceCategory",
                columns: new[] { "NameFa", "NameEn", "CreatedAt" },
                values: new object[,]
                {
                    { "نظافت", "Cleaning", added },
                    { "سرویس آسانسور", "Elevator servicing", added },
                    { "خدمات آب", "Water services", added },
                    { "خدمات برق", "Electricity services", added },
                    { "خدمات گاز", "Gas services", added },
                    { "لوله‌کشی", "Plumbing", added },
                    { "گرمایش و سرمایش", "Heating and cooling", added },
                    { "باغبانی", "Gardening", added },
                    { "نگهبانی", "Security", added },
                    { "گردآوری پسماند", "Waste collection", added },
                    { "تعمیر و ساخت‌وساز", "Repairs and construction", added },
                    { "دیگر", "Other", added },
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PartyContact",
                schema: "People");

            migrationBuilder.DropTable(
                name: "PartyServiceCategory",
                schema: "People");

            migrationBuilder.DropTable(
                name: "PaymentDetail",
                schema: "People");

            migrationBuilder.DropTable(
                name: "ServiceCategory",
                schema: "People");

            migrationBuilder.DropColumn(
                name: "Address",
                schema: "People",
                table: "BuildingParty");

            migrationBuilder.DropColumn(
                name: "Phone",
                schema: "People",
                table: "BuildingParty");

            migrationBuilder.DropColumn(
                name: "SearchName",
                schema: "People",
                table: "BuildingParty");
        }
    }
}
