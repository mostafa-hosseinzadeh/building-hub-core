using BuildingHub.Domain.Platform;
using BuildingHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BuildingHub.Infrastructure.Persistence.Configurations;

internal sealed class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    /// <summary>Routes are unique (R-0023 FR-3); they are stored in lower case, so the index ignores case. Buildings
    /// without a route yet are left out of it.</summary>
    public const string RouteIndex = "IX_Tenant_Route";

    /// <summary>Routes are stored in lower case. SQL Server replaces the condition (BuildingHubDbContext).</summary>
    public const string RouteCheck = "CK_Tenant_Route";

    public void Configure(EntityTypeBuilder<Tenant> entity)
    {
        entity.ToTable("Tenant", "Tenancy");
        entity.MapTracked();
        entity.Property(t => t.Route).HasMaxLength(Tenant.RouteMaxLength);
        entity.HasIndex(t => t.Route).IsUnique().HasFilter("\"Route\" IS NOT NULL").HasDatabaseName(RouteIndex);
        entity.ToTable(t => t.HasCheckConstraint(RouteCheck, "\"Route\" = LOWER(\"Route\")"));
        entity.MapEnumAsText(t => t.Status, nameof(Tenant.Status));
        entity.Property(t => t.StatusReason).HasMaxLength(Tenant.ReasonMaxLength);
        entity.ToTable(t => t.HasCheckConstraint(
            "CK_Tenant_MaxFileKilobytes", $"\"MaxFileKilobytes\" BETWEEN {Tenant.MinFileKilobytes} AND {Tenant.MaxFileKilobytesLimit}"));
    }
}

internal sealed class TenantRouteConfiguration : IEntityTypeConfiguration<TenantRoute>
{
    /// <summary>A route in use, current or redirecting, belongs to one building (R-0023 FR-4).</summary>
    public const string RouteInUseIndex = "IX_TenantRoute_Route";

    /// <summary>Routes are stored in lower case. SQL Server replaces the condition (BuildingHubDbContext).</summary>
    public const string RouteCheck = "CK_TenantRoute_Route";

    public void Configure(EntityTypeBuilder<TenantRoute> entity)
    {
        entity.ToTable("TenantRoute", "Tenancy");
        entity.MapTracked();
        entity.Property(r => r.Route).HasMaxLength(Tenant.RouteMaxLength).IsRequired();
        entity.HasIndex(r => r.Route).IsUnique().HasFilter("\"RedirectRemovedAt\" IS NULL").HasDatabaseName(RouteInUseIndex);
        entity.HasIndex(r => r.TenantId);
        entity.HasOne<Tenant>().WithMany().HasForeignKey(r => r.TenantId).OnDelete(DeleteBehavior.Restrict);
        entity.ToTable(t => t.HasCheckConstraint(RouteCheck, "\"Route\" = LOWER(\"Route\")"));
    }
}

internal sealed class PlatformSettingsConfiguration : IEntityTypeConfiguration<PlatformSettings>
{
    public void Configure(EntityTypeBuilder<PlatformSettings> entity)
    {
        entity.ToTable("PlatformSettings", "System");
        entity.MapTracked();
        entity.MapEnumAsText(s => s.BotMessenger, nameof(PlatformSettings.BotMessenger));
        entity.Property(s => s.BotUserName).HasMaxLength(PlatformSettings.BotUserNameMaxLength);
        entity.Ignore(s => s.BotLink);
        entity.Ignore(s => s.BotConfigured);
        entity.Property(s => s.BotTokenProtected).HasMaxLength(2000);
        entity.Property(s => s.BotProxyProtected).HasMaxLength(2000);
        entity.Property(s => s.BotWebhookSecretProtected).HasMaxLength(2000);

        // One row, created by the migration.
        entity.ToTable(t => t.HasCheckConstraint("CK_PlatformSettings_Single", "\"Id\" = 1"));
        entity.ToTable(t => t.HasCheckConstraint(
            "CK_PlatformSettings_LookupLimitPerDay", $"\"LookupLimitPerDay\" BETWEEN 1 AND {PlatformSettings.MaxLookupLimit}"));
        entity.Property(s => s.MaxBuildingsPerUser).HasDefaultValue(PlatformSettings.DefaultMaxBuildingsPerUser);
        entity.ToTable(t => t.HasCheckConstraint(
            "CK_PlatformSettings_MaxBuildingsPerUser", $"\"MaxBuildingsPerUser\" BETWEEN 0 AND {PlatformSettings.MaxBuildingsLimit}"));
    }
}

internal sealed class MembershipConfiguration : IEntityTypeConfiguration<Membership>
{
    /// <summary>One membership per account and building (ADR 0021 point 1).</summary>
    public const string UserIndex = "IX_Membership_UserId";

    public void Configure(EntityTypeBuilder<Membership> entity)
    {
        entity.ToTable("Membership", "Tenancy");
        entity.MapTenantOwned();
        entity.MapEnumAsText(m => m.Status, nameof(Membership.Status));
        entity.Ignore(m => m.IsActive);
        entity.HasOne<Access.UserAccount>().WithMany().HasForeignKey(m => m.UserId).OnDelete(DeleteBehavior.Restrict);
        entity.HasIndex(m => new { m.TenantId, m.UserId }).IsUnique().HasDatabaseName(UserIndex);
        // The building switcher and the invitations read one account's memberships across buildings.
        entity.HasIndex(m => m.UserId).HasDatabaseName("IX_Membership_AccountId");
    }
}
