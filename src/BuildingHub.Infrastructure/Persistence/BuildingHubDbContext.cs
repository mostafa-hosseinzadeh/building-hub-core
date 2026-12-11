using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Infrastructure.Persistence;

/// <summary>The single database context (docs/database/README.md). Names are PascalCase, as EF Core produces them.</summary>
public sealed class BuildingHubDbContext(DbContextOptions<BuildingHubDbContext> options) : DbContext(options)
{
    /// <summary>The schemas created by the first migration, one per feature area.</summary>
    public static IReadOnlyList<string> Schemas { get; } =
    [
        "Building", "People", "Access", "Rules", "Ledger", "Charges", "Payments",
        "Treasury", "BankImport", "Handover", "Files", "Audit", "Importing", "System",
    ];

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(BuildingHubDbContext).Assembly);
    }
}
