using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildingHub.Infrastructure.Migrations.PostgreSql.Migrations
{
    /// <inheritdoc />
    public partial class BuildingFileLimit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "MaxFileKilobytes",
                schema: "Tenancy",
                table: "Tenant",
                type: "integer",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Tenant_MaxFileKilobytes",
                schema: "Tenancy",
                table: "Tenant",
                sql: "\"MaxFileKilobytes\" BETWEEN 100 AND 5120");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Tenant_MaxFileKilobytes",
                schema: "Tenancy",
                table: "Tenant");

            migrationBuilder.DropColumn(
                name: "MaxFileKilobytes",
                schema: "Tenancy",
                table: "Tenant");
        }
    }
}
