using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildingHub.Infrastructure.Migrations.PostgreSql.Migrations
{
    /// <inheritdoc />
    public partial class ApartmentRatio : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ApartmentAttributeValue_Attribute",
                schema: "Building",
                table: "ApartmentAttributeValue");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ApartmentAttributeValue_Attribute",
                schema: "Building",
                table: "ApartmentAttributeValue",
                sql: "\"Attribute\" IN ('Area', 'ParkingSpaces', 'StorageUnits', 'Ratio')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ApartmentAttributeValue_Attribute",
                schema: "Building",
                table: "ApartmentAttributeValue");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ApartmentAttributeValue_Attribute",
                schema: "Building",
                table: "ApartmentAttributeValue",
                sql: "\"Attribute\" IN ('Area', 'ParkingSpaces', 'StorageUnits')");
        }
    }
}
