using BuildingHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildingHub.Infrastructure.Migrations.PostgreSql.Migrations
{
    /// <summary>Creates one schema per feature area (docs/database/README.md).</summary>
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var schema in BuildingHubDbContext.Schemas)
            {
                migrationBuilder.EnsureSchema(schema);
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // "System" holds the migration history table, which EF Core removes itself.
            foreach (var schema in BuildingHubDbContext.Schemas.Where(s => s != "System").Reverse())
            {
                migrationBuilder.DropSchema(schema);
            }
        }
    }
}
