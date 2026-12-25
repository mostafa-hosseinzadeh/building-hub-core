using System.Linq.Expressions;
using BuildingHub.Domain.Buildings;
using BuildingHub.Domain.Files;
using BuildingHub.Domain.Rules;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BuildingHub.Infrastructure.Persistence.Configurations;

internal sealed class DecisionConfiguration : IEntityTypeConfiguration<Decision>
{
    public void Configure(EntityTypeBuilder<Decision> entity)
    {
        entity.ToTable("Decision", "Rules");
        entity.MapTenantOwned();
        entity.MapEnumAsText(d => d.Source, nameof(Decision.Source));
        entity.Property(d => d.Title).HasMaxLength(Decision.TitleMaxLength).IsRequired();
        entity.Property(d => d.Notes).HasMaxLength(Decision.NotesMaxLength);
        entity.HasIndex(d => new { d.TenantId, d.DecisionDate });
    }
}

internal sealed class DecisionFileConfiguration : IEntityTypeConfiguration<DecisionFile>
{
    public void Configure(EntityTypeBuilder<DecisionFile> entity)
    {
        entity.ToTable("DecisionFile", "Rules");
        entity.MapTenantOwned();
        entity.HasOne<Decision>().WithMany()
            .HasForeignKey(f => new { f.TenantId, f.DecisionId }).HasPrincipalKey(d => new { d.TenantId, d.Id }).OnDelete(DeleteBehavior.Restrict);

        // A file has one owner, and an owned file cannot be deleted (R-0017 FR-5).
        entity.HasOne<StoredFile>().WithMany().HasForeignKey(f => f.FileId).OnDelete(DeleteBehavior.Restrict);
        entity.HasIndex(f => f.FileId).IsUnique();
    }
}

internal sealed class RuleConfiguration : IEntityTypeConfiguration<Rule>
{
    public void Configure(EntityTypeBuilder<Rule> entity)
    {
        entity.ToTable("Rule", "Rules");
        entity.MapTenantOwned();
        entity.MapEnumAsText(r => r.Category, nameof(Rule.Category));
        entity.Property(r => r.NameFa).HasMaxLength(Rule.NameMaxLength).IsRequired();
        entity.Property(r => r.NameEn).HasMaxLength(Rule.NameMaxLength);
        entity.HasOne<Block>().WithMany()
            .HasForeignKey(r => new { r.TenantId, r.BlockId }).HasPrincipalKey(b => new { b.TenantId, b.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasMany(r => r.Versions).WithOne()
            .HasForeignKey(v => new { v.TenantId, v.RuleId }).HasPrincipalKey(r => new { r.TenantId, r.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.Navigation(r => r.Versions).HasField("_versions");
    }
}

internal sealed class RuleVersionConfiguration : IEntityTypeConfiguration<RuleVersion>
{
    public void Configure(EntityTypeBuilder<RuleVersion> entity)
    {
        entity.ToTable("RuleVersion", "Rules");
        entity.MapTenantOwned();
        entity.Property(v => v.TextFa).HasMaxLength(RuleVersion.TextMaxLength).IsRequired();
        entity.Property(v => v.TextEn).HasMaxLength(RuleVersion.TextMaxLength);
        entity.Ignore(v => v.IsInUse);
        entity.Ignore(v => v.NextStartsFrom);
        entity.MapSettings(v => v.Settings);
        entity.HasOne<Decision>().WithMany()
            .HasForeignKey(v => new { v.TenantId, v.DecisionId }).HasPrincipalKey(d => new { d.TenantId, d.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<Decision>().WithMany()
            .HasForeignKey(v => new { v.TenantId, v.EndDecisionId }).HasPrincipalKey(d => new { d.TenantId, d.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasIndex(v => new { v.TenantId, v.RuleId, v.Number }).IsUnique().HasDatabaseName("IX_RuleVersion_Number");
        entity.ToTable(t =>
        {
            t.HasCheckConstraint("CK_RuleVersion_Dates", "\"EffectiveTo\" IS NULL OR \"EffectiveTo\" >= \"EffectiveFrom\"");
            t.HasCheckConstraint(
                "CK_RuleVersion_DecidedTo",
                "(\"DecidedTo\" IS NULL AND \"EndDecisionId\" IS NULL) OR (\"DecidedTo\" IS NOT NULL AND \"EffectiveTo\" IS NOT NULL AND \"EffectiveTo\" <= \"DecidedTo\")");
            t.HasCheckConstraint(
                "CK_RuleVersion_InUseThrough",
                "\"InUseThrough\" IS NULL OR (\"InUseThrough\" >= \"EffectiveFrom\" AND (\"EffectiveTo\" IS NULL OR \"InUseThrough\" <= \"EffectiveTo\"))");
        });

        // Versions of a rule never overlap (R-0006 FR-4): the migration adds EX_RuleVersion_NoOverlap.
    }
}

internal static class RuleSettingsMapping
{
    /// <summary>How a cost is split, in columns of their own with their CHECK constraints: all set or none.</summary>
    public static void MapSettings<T>(this EntityTypeBuilder<T> entity, Expression<Func<T, RuleSettings?>> property)
        where T : class
    {
        entity.ComplexProperty(property, settings =>
        {
            settings.Property(s => s.SplitMethod).HasColumnName("SplitMethod").HasConversion<string>().HasMaxLength(40);
            settings.Property(s => s.Vacancy).HasColumnName("Vacancy").HasConversion<string>().HasMaxLength(40);
            settings.Property(s => s.VacancyPercent).HasColumnName("VacancyPercent").HasPrecision(5, 2);
            settings.Property(s => s.Proration).HasColumnName("Proration").HasConversion<string>().HasMaxLength(40);
            settings.Property(s => s.RoundingUnit).HasColumnName("RoundingUnit");
            settings.Property(s => s.BufferPercent).HasColumnName("BufferPercent").HasPrecision(5, 2);
        });
        var table = typeof(T).Name;
        entity.ToTable(t =>
        {
            t.HasCheckConstraint(
                $"CK_{table}_Settings",
                "(\"SplitMethod\" IS NULL AND \"Vacancy\" IS NULL AND \"VacancyPercent\" IS NULL AND \"Proration\" IS NULL AND \"RoundingUnit\" IS NULL AND \"BufferPercent\" IS NULL)"
                + " OR (\"SplitMethod\" IS NOT NULL AND \"Vacancy\" IS NOT NULL AND \"Proration\" IS NOT NULL AND \"RoundingUnit\" IS NOT NULL AND \"BufferPercent\" IS NOT NULL)");
            t.HasCheckConstraint($"CK_{table}_SplitMethod", $"\"SplitMethod\" IN ({Names<SplitMethod>()})");
            t.HasCheckConstraint($"CK_{table}_Vacancy", $"\"Vacancy\" IN ({Names<VacancyTreatment>()})");
            t.HasCheckConstraint(
                $"CK_{table}_VacancyPercent",
                "(\"Vacancy\" = 'Percentage' AND \"VacancyPercent\" IS NOT NULL AND \"VacancyPercent\" > 0 AND \"VacancyPercent\" < 100)"
                + " OR ((\"Vacancy\" IS NULL OR \"Vacancy\" <> 'Percentage') AND \"VacancyPercent\" IS NULL)");
            t.HasCheckConstraint($"CK_{table}_Proration", $"\"Proration\" IN ({Names<Proration>()})");
            t.HasCheckConstraint($"CK_{table}_RoundingUnit", $"\"RoundingUnit\" IN ({string.Join(", ", RuleSettings.RoundingUnits)})");
            t.HasCheckConstraint($"CK_{table}_BufferPercent", "\"BufferPercent\" BETWEEN 0 AND 10");
        });
    }

    private static string Names<TEnum>()
        where TEnum : struct, Enum =>
        string.Join(", ", Enum.GetNames<TEnum>().Select(n => $"'{n}'"));
}
