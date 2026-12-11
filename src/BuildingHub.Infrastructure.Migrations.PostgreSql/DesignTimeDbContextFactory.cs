using BuildingHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace BuildingHub.Infrastructure.Migrations.PostgreSql;

/// <summary>
/// Used only by <c>dotnet ef</c>. Adding a migration does not connect to a database; commands that do
/// read <c>ConnectionStrings__BuildingHub</c> from the environment.
/// </summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<BuildingHubDbContext>
{
    public BuildingHubDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__BuildingHub")
            ?? "Host=localhost;Database=BuildingHubDesign";
        var options = new DbContextOptionsBuilder<BuildingHubDbContext>()
            .UseBuildingHubDatabase(connectionString)
            .Options;
        return new BuildingHubDbContext(options);
    }
}
