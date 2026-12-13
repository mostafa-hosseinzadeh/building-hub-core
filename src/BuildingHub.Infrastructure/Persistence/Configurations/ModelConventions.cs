using BuildingHub.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BuildingHub.Infrastructure.Persistence.Configurations;

/// <summary>Shared mapping rules from docs/database/README.md.</summary>
internal static class ModelConventions
{
    /// <summary>Change metadata, and <c>xmin</c> as the optimistic concurrency token.</summary>
    public static void MapTracked<T>(this EntityTypeBuilder<T> entity)
        where T : TrackedEntity
    {
        entity.HasKey(e => e.Id);
        entity.Property(e => e.Id).UseIdentityByDefaultColumn();
        entity.Property<uint>("Version").IsRowVersion();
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
