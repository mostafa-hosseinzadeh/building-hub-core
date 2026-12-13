using BuildingHub.Domain.Buildings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BuildingHub.Infrastructure.Persistence.Configurations;

internal sealed class BuildingConfiguration : IEntityTypeConfiguration<Building>
{
    public void Configure(EntityTypeBuilder<Building> entity)
    {
        entity.ToTable("Building", "Building");
        entity.MapTracked();
        entity.Property(b => b.Name).HasMaxLength(Building.NameMaxLength).IsRequired();
        entity.Property(b => b.Address).HasMaxLength(Building.AddressMaxLength);
        entity.Property(b => b.TimeZone).HasMaxLength(64).IsRequired();
        entity.MapEnumAsText(b => b.DefaultCurrencyUnit, nameof(Building.DefaultCurrencyUnit));
        entity.MapEnumAsText(b => b.DefaultDigits, nameof(Building.DefaultDigits));
        entity.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Building_FiscalYearStartMonth", "\"FiscalYearStartMonth\" BETWEEN 1 AND 12");
            t.HasCheckConstraint("CK_Building_FiscalYearStartDay", "\"FiscalYearStartDay\" BETWEEN 1 AND 31");
        });
        // A single building (R-0001 FR-1): the migration adds the unique index IX_Building_Single on (true).
    }
}
