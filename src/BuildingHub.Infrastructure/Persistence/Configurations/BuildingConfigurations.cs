using BuildingHub.Domain.Buildings;
using BuildingHub.Domain.Ledger;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BuildingHub.Infrastructure.Persistence.Configurations;

internal sealed class BuildingConfiguration : IEntityTypeConfiguration<Building>
{
    /// <summary>One settings row per building.</summary>
    public const string SingleIndex = "IX_Building_Single";

    public void Configure(EntityTypeBuilder<Building> entity)
    {
        entity.ToTable("Building", "Building");
        entity.MapTenantOwned();
        entity.Property(b => b.Name).HasMaxLength(Building.NameMaxLength).IsRequired();
        entity.Property(b => b.Address).HasMaxLength(Building.AddressMaxLength);
        entity.Property(b => b.TimeZone).HasMaxLength(64).IsRequired();
        entity.MapEnumAsText(b => b.DefaultCurrencyUnit, nameof(Building.DefaultCurrencyUnit));
        entity.MapEnumAsText(b => b.DefaultDigits, nameof(Building.DefaultDigits));
        entity.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Building_FiscalYearStartMonth", "\"FiscalYearStartMonth\" BETWEEN 1 AND 12");
            t.HasCheckConstraint("CK_Building_FiscalYearStartDay", $"\"FiscalYearStartDay\" BETWEEN 1 AND {FiscalYear.MaxStartDay}");
        });
        // One settings row per building (ADR 0020).
        entity.HasIndex(b => b.TenantId).IsUnique().HasDatabaseName(SingleIndex);
    }
}

internal sealed class BlockConfiguration : IEntityTypeConfiguration<Block>
{
    public void Configure(EntityTypeBuilder<Block> entity)
    {
        entity.ToTable("Block", "Building");
        entity.MapTenantOwned();
        entity.Property(b => b.Name).HasMaxLength(Block.NameMaxLength);
        entity.HasIndex(b => new { b.TenantId, b.Name }).IsUnique().HasDatabaseName("IX_Block_Name");
    }
}

internal sealed class ApartmentConfiguration : IEntityTypeConfiguration<Apartment>
{
    /// <summary>Unique apartment numbers within a block (R-0001 AC-2, R-0028 FR-4).</summary>
    public const string NumberIndex = "IX_Apartment_Number";

    public void Configure(EntityTypeBuilder<Apartment> entity)
    {
        entity.ToTable("Apartment", "Building");
        entity.MapTenantOwned();
        entity.Property(a => a.Number).HasMaxLength(Apartment.NumberMaxLength).IsRequired();
        entity.Property(a => a.Note).HasMaxLength(Apartment.NoteMaxLength);
        entity.HasOne<Block>().WithMany()
            .HasForeignKey(a => new { a.TenantId, a.BlockId }).HasPrincipalKey(b => new { b.TenantId, b.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasIndex(a => new { a.TenantId, a.BlockId, a.Number }).IsUnique().HasDatabaseName(NumberIndex);
        entity.HasMany(a => a.AttributeValues).WithOne()
            .HasForeignKey(v => new { v.TenantId, v.ApartmentId }).HasPrincipalKey(a => new { a.TenantId, a.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.Navigation(a => a.AttributeValues).HasField("_attributeValues");
        entity.ToTable(t => t.HasCheckConstraint(
            "CK_Apartment_Floor",
            $"\"Floor\" IS NULL OR \"Floor\" BETWEEN {Apartment.MinFloor} AND {Apartment.MaxFloor}"));
    }
}

internal sealed class ApartmentAttributeValueConfiguration : IEntityTypeConfiguration<ApartmentAttributeValue>
{
    public void Configure(EntityTypeBuilder<ApartmentAttributeValue> entity)
    {
        entity.ToTable("ApartmentAttributeValue", "Building");
        entity.MapTenantOwned();
        entity.MapEnumAsText(v => v.Attribute, nameof(ApartmentAttributeValue.Attribute));
        entity.Property(v => v.Value).HasPrecision(12, 2);
        entity.ToTable(t =>
        {
            t.HasCheckConstraint("CK_ApartmentAttributeValue_Dates", "\"EffectiveTo\" IS NULL OR \"EffectiveTo\" >= \"EffectiveFrom\"");
            t.HasCheckConstraint("CK_ApartmentAttributeValue_Value", "\"Value\" >= 0");
        });
        // No overlapping values of one attribute (R-0001 FR-3): the migration adds the exclusion constraint
        // EX_ApartmentAttributeValue_NoOverlap.
    }
}
