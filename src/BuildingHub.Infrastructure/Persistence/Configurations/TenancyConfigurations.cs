using BuildingHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BuildingHub.Infrastructure.Persistence.Configurations;

internal sealed class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    /// <summary>Routes are unique (R-0023 FR-3); they are stored in lower case, so the index ignores case.</summary>
    public const string RouteIndex = "IX_Tenant_Route";

    /// <summary>Routes are stored in lower case. SQL Server replaces the condition (BuildingHubDbContext).</summary>
    public const string RouteCheck = "CK_Tenant_Route";

    public void Configure(EntityTypeBuilder<Tenant> entity)
    {
        entity.ToTable("Tenant", "Tenancy");
        entity.MapTracked();
        entity.Property(t => t.Route).HasMaxLength(Tenant.RouteMaxLength).IsRequired();
        entity.HasIndex(t => t.Route).IsUnique().HasDatabaseName(RouteIndex);
        entity.ToTable(t => t.HasCheckConstraint(RouteCheck, "\"Route\" = LOWER(\"Route\")"));
        entity.MapEnumAsText(t => t.Status, nameof(Tenant.Status));
    }
}
