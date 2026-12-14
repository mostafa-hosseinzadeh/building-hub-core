using BuildingHub.Domain.Common;
using BuildingHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BuildingHub.Infrastructure.Persistence.Configurations;

/// <summary>Shared mapping rules from docs/database/README.md.</summary>
internal static class ModelConventions
{
    /// <summary>The key and change metadata. The concurrency token <c>Version</c> depends on the engine and is added by
    /// <see cref="BuildingHubDbContext"/>: <c>xmin</c> on PostgreSQL, <c>rowversion</c> on SQL Server.</summary>
    public static void MapTracked<T>(this EntityTypeBuilder<T> entity)
        where T : TrackedEntity
    {
        entity.HasKey(e => e.Id);
        entity.Property(e => e.Id).UseIdentityByDefaultColumn();
    }

    /// <summary>A building-owned table (ADR 0020): the unique key <c>("TenantId", "Id")</c> that foreign keys between
    /// building-owned tables point to, so the database itself refuses a reference into another building, and the
    /// foreign key to the tenant. The query filter is added by <see cref="BuildingHubDbContext"/>.</summary>
    public static void MapTenantOwned<T>(this EntityTypeBuilder<T> entity)
        where T : TrackedEntity, ITenantOwned
    {
        entity.MapTracked();
        entity.HasAlternateKey(e => new { e.TenantId, e.Id }).HasName($"AK_{typeof(T).Name}_TenantId_Id");
        entity.HasOne<Tenant>().WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Restrict);
    }

    /// <summary>An enum stored as text, with a CHECK constraint listing the allowed names.</summary>
    public static void MapEnumAsText<T, TEnum>(this EntityTypeBuilder<T> entity, System.Linq.Expressions.Expression<Func<T, TEnum>> property, string column)
        where T : class
        where TEnum : struct, Enum
    {
        entity.Property(property).HasConversion<string>().HasMaxLength(40);
        var names = string.Join(", ", Enum.GetNames<TEnum>().Select(n => $"'{n}'"));
        entity.ToTable(t => t.HasCheckConstraint($"CK_{typeof(T).Name}_{column}", $"\"{column}\" IN ({names})"));
    }

    public static void MapNullableEnumAsText<T, TEnum>(this EntityTypeBuilder<T> entity, System.Linq.Expressions.Expression<Func<T, TEnum?>> property, string column)
        where T : class
        where TEnum : struct, Enum
    {
        entity.Property(property).HasConversion<string>().HasMaxLength(40);
        var names = string.Join(", ", Enum.GetNames<TEnum>().Select(n => $"'{n}'"));
        entity.ToTable(t => t.HasCheckConstraint($"CK_{typeof(T).Name}_{column}", $"\"{column}\" IS NULL OR \"{column}\" IN ({names})"));
    }
}
