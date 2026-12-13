using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace BuildingHub.Infrastructure.Migrations.PostgreSql.Migrations
{
    /// <inheritdoc />
    public partial class People : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "People");

            migrationBuilder.CreateTable(
                name: "Headcount",
                schema: "People",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ApartmentId = table.Column<long>(type: "bigint", nullable: false),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ToDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Count = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Headcount", x => x.Id);
                    table.CheckConstraint("CK_Headcount_Count", "\"Count\" BETWEEN 0 AND 100");
                    table.CheckConstraint("CK_Headcount_Dates", "\"ToDate\" IS NULL OR \"ToDate\" >= \"FromDate\"");
                    table.ForeignKey(
                        name: "FK_Headcount_Apartment_ApartmentId",
                        column: x => x.ApartmentId,
                        principalSchema: "Building",
                        principalTable: "Apartment",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Person",
                schema: "People",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    DisplayName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Phone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                    UserAccountId = table.Column<long>(type: "bigint", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Person", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Person_UserAccount_UserAccountId",
                        column: x => x.UserAccountId,
                        principalSchema: "Access",
                        principalTable: "UserAccount",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "VacancyPeriod",
                schema: "People",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ApartmentId = table.Column<long>(type: "bigint", nullable: false),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ToDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VacancyPeriod", x => x.Id);
                    table.CheckConstraint("CK_VacancyPeriod_Dates", "\"ToDate\" IS NULL OR \"ToDate\" >= \"FromDate\"");
                    table.ForeignKey(
                        name: "FK_VacancyPeriod_Apartment_ApartmentId",
                        column: x => x.ApartmentId,
                        principalSchema: "Building",
                        principalTable: "Apartment",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Tenure",
                schema: "People",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ApartmentId = table.Column<long>(type: "bigint", nullable: false),
                    Kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ToDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ContactPersonId = table.Column<long>(type: "bigint", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Tenure", x => x.Id);
                    table.CheckConstraint("CK_Tenure_Contact", "\"Kind\" = 'Residency' OR \"ContactPersonId\" IS NULL");
                    table.CheckConstraint("CK_Tenure_Dates", "\"ToDate\" IS NULL OR \"ToDate\" >= \"FromDate\"");
                    table.CheckConstraint("CK_Tenure_Kind", "\"Kind\" IN ('Ownership', 'Residency')");
                    table.ForeignKey(
                        name: "FK_Tenure_Apartment_ApartmentId",
                        column: x => x.ApartmentId,
                        principalSchema: "Building",
                        principalTable: "Apartment",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Tenure_Person_ContactPersonId",
                        column: x => x.ContactPersonId,
                        principalSchema: "People",
                        principalTable: "Person",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CoOwner",
                schema: "People",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenureId = table.Column<long>(type: "bigint", nullable: false),
                    PersonId = table.Column<long>(type: "bigint", nullable: false),
                    SharePercent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CoOwner", x => x.Id);
                    table.CheckConstraint("CK_CoOwner_SharePercent", "\"SharePercent\" > 0 AND \"SharePercent\" <= 100");
                    table.ForeignKey(
                        name: "FK_CoOwner_Person_PersonId",
                        column: x => x.PersonId,
                        principalSchema: "People",
                        principalTable: "Person",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CoOwner_Tenure_TenureId",
                        column: x => x.TenureId,
                        principalSchema: "People",
                        principalTable: "Tenure",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CoOwner_PersonId",
                schema: "People",
                table: "CoOwner",
                column: "PersonId");

            migrationBuilder.CreateIndex(
                name: "IX_CoOwner_TenureId_PersonId",
                schema: "People",
                table: "CoOwner",
                columns: new[] { "TenureId", "PersonId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Headcount_ApartmentId",
                schema: "People",
                table: "Headcount",
                column: "ApartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_Person_UserAccountId",
                schema: "People",
                table: "Person",
                column: "UserAccountId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Tenure_ApartmentId_Kind_FromDate",
                schema: "People",
                table: "Tenure",
                columns: new[] { "ApartmentId", "Kind", "FromDate" });

            migrationBuilder.CreateIndex(
                name: "IX_Tenure_ContactPersonId",
                schema: "People",
                table: "Tenure",
                column: "ContactPersonId");

            migrationBuilder.CreateIndex(
                name: "IX_VacancyPeriod_ApartmentId",
                schema: "People",
                table: "VacancyPeriod",
                column: "ApartmentId");

            migrationBuilder.Sql(PeopleSql.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(PeopleSql.Down);

            migrationBuilder.DropTable(
                name: "CoOwner",
                schema: "People");

            migrationBuilder.DropTable(
                name: "Headcount",
                schema: "People");

            migrationBuilder.DropTable(
                name: "VacancyPeriod",
                schema: "People");

            migrationBuilder.DropTable(
                name: "Tenure",
                schema: "People");

            migrationBuilder.DropTable(
                name: "Person",
                schema: "People");
        }
    }
}
