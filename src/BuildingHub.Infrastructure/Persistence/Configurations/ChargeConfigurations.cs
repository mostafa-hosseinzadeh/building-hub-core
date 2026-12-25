using System.Text.Json;
using BuildingHub.Domain.Buildings;
using BuildingHub.Domain.Charges;
using BuildingHub.Domain.Charges.Allocation;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.People;
using BuildingHub.Domain.Rules;
using BuildingHub.Domain.Treasury;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace BuildingHub.Infrastructure.Persistence.Configurations;

internal sealed class ChargeBatchConfiguration : IEntityTypeConfiguration<ChargeBatch>
{
    public void Configure(EntityTypeBuilder<ChargeBatch> entity)
    {
        entity.ToTable("ChargeBatch", "Charges");
        entity.MapTenantOwned();
        entity.MapRecord(b => new { b.TenantId, b.JournalEntryId });
        entity.MapEnumAsText(b => b.State, nameof(ChargeBatch.State));
        entity.Property(b => b.Name).HasMaxLength(ChargeBatch.NameMaxLength).IsRequired();
        entity.Property(b => b.Total).HasConversion<MoneyConverter>();
        entity.Ignore(b => b.Period);
        entity.HasOne<RecurringCharge>().WithMany()
            .HasForeignKey(b => new { b.TenantId, b.RecurringChargeId }).HasPrincipalKey(r => new { r.TenantId, r.Id }).OnDelete(DeleteBehavior.Restrict);

        // The lines of a draft go with it; those of an issued charge are held by its shares and debts.
        entity.HasMany(b => b.Lines).WithOne()
            .HasForeignKey(l => new { l.TenantId, l.BatchId }).HasPrincipalKey(b => new { b.TenantId, b.Id }).OnDelete(DeleteBehavior.Cascade);
        entity.Navigation(b => b.Lines).HasField("_lines");
        entity.HasIndex(b => new { b.TenantId, b.PeriodFrom });
        entity.ToTable(t =>
        {
            t.HasCheckConstraint("CK_ChargeBatch_Period", "\"PeriodTo\" >= \"PeriodFrom\"");
            t.HasCheckConstraint(
                "CK_ChargeBatch_Issued",
                "(\"State\" = 'Draft' AND \"IssueDate\" IS NULL AND \"DueDate\" IS NULL AND \"Total\" IS NULL AND \"JournalEntryId\" IS NULL)"
                + " OR (\"State\" <> 'Draft' AND \"IssueDate\" IS NOT NULL AND \"DueDate\" IS NOT NULL AND \"DueDate\" >= \"IssueDate\" AND \"Total\" IS NOT NULL AND \"Total\" > 0)");
        });
    }
}

internal sealed class RecurringChargeConfiguration : IEntityTypeConfiguration<RecurringCharge>
{
    public void Configure(EntityTypeBuilder<RecurringCharge> entity)
    {
        entity.ToTable("RecurringCharge", "Charges");
        entity.MapTenantOwned();
        entity.Property(r => r.Name).HasMaxLength(RecurringCharge.NameMaxLength).IsRequired();
        entity.HasMany(r => r.Lines).WithOne()
            .HasForeignKey(l => new { l.TenantId, l.RecurringChargeId }).HasPrincipalKey(r => new { r.TenantId, r.Id }).OnDelete(DeleteBehavior.Cascade);
        entity.Navigation(r => r.Lines).HasField("_lines");
    }
}

internal sealed class ChargeLineConfiguration : IEntityTypeConfiguration<ChargeLine>
{
    public void Configure(EntityTypeBuilder<ChargeLine> entity)
    {
        entity.ToTable("ChargeLine", "Charges");
        entity.MapTenantOwned();
        entity.Property(l => l.Amount).HasConversion<MoneyConverter>();
        entity.Property(l => l.Note).HasMaxLength(ChargeLine.NoteMaxLength);
        entity.MapSettings(l => l.Settings);
        entity.HasOne<CostCategory>().WithMany()
            .HasForeignKey(l => new { l.TenantId, l.CategoryId }).HasPrincipalKey(c => new { c.TenantId, c.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<Block>().WithMany()
            .HasForeignKey(l => new { l.TenantId, l.BlockId }).HasPrincipalKey(b => new { b.TenantId, b.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<Rule>().WithMany()
            .HasForeignKey(l => new { l.TenantId, l.RuleId }).HasPrincipalKey(r => new { r.TenantId, r.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<RuleVersion>().WithMany()
            .HasForeignKey(l => new { l.TenantId, l.RuleVersionId }).HasPrincipalKey(v => new { v.TenantId, v.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<Expense>().WithMany()
            .HasForeignKey(l => new { l.TenantId, l.ExpenseId }).HasPrincipalKey(e => new { e.TenantId, e.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasMany(l => l.Apartments).WithOne()
            .HasForeignKey(a => new { a.TenantId, a.ChargeLineId }).HasPrincipalKey(l => new { l.TenantId, l.Id }).OnDelete(DeleteBehavior.Cascade);
        entity.Navigation(l => l.Apartments).HasField("_apartments");
        entity.ToTable(t =>
        {
            t.HasCheckConstraint("CK_ChargeLine_Owner", "(\"BatchId\" IS NULL AND \"RecurringChargeId\" IS NOT NULL) OR (\"BatchId\" IS NOT NULL AND \"RecurringChargeId\" IS NULL)");
            t.HasCheckConstraint("CK_ChargeLine_Amount", "\"Amount\" > 0");

            // Settings of its own, or a rule whose settings are copied when it is issued.
            t.HasCheckConstraint("CK_ChargeLine_Rule", "(\"RuleId\" IS NOT NULL OR \"SplitMethod\" IS NOT NULL) AND (\"RuleVersionId\" IS NULL OR (\"RuleId\" IS NOT NULL AND \"SplitMethod\" IS NOT NULL))");
        });
    }
}

internal sealed class ChargeLineApartmentConfiguration : IEntityTypeConfiguration<ChargeLineApartment>
{
    public void Configure(EntityTypeBuilder<ChargeLineApartment> entity)
    {
        entity.ToTable("ChargeLineApartment", "Charges");
        entity.MapTenantOwned();
        entity.Property(a => a.Amount).HasConversion<MoneyConverter>();
        entity.HasOne<Apartment>().WithMany()
            .HasForeignKey(a => new { a.TenantId, a.ApartmentId }).HasPrincipalKey(a => new { a.TenantId, a.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasIndex(a => new { a.TenantId, a.ChargeLineId, a.ApartmentId }).IsUnique().HasDatabaseName("IX_ChargeLineApartment_Apartment");
        entity.ToTable(t => t.HasCheckConstraint("CK_ChargeLineApartment_Amount", "\"Amount\" > 0"));
    }
}

internal sealed class ChargeLineShareConfiguration : IEntityTypeConfiguration<ChargeLineShare>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public void Configure(EntityTypeBuilder<ChargeLineShare> entity)
    {
        entity.ToTable("ChargeLineShare", "Charges");
        entity.MapTenantOwned();
        entity.Property(s => s.Weight).HasPrecision(28, 8);
        entity.MapMoney(s => s.Share);
        entity.MapMoney(s => s.Rounding);
        entity.MapMoney(s => s.Buffer);

        // Read only together with its share, never searched.
        entity.Property(s => s.Basis).IsRequired().HasConversion(
            basis => JsonSerializer.Serialize(basis.Select(b => new StoredBasis(b.Days.Start, b.Days.End, b.Value, b.IsVacant)), Json),
            text => JsonSerializer.Deserialize<List<StoredBasis>>(text, Json)!.ConvertAll(b => new ShareBasis(new DateRange(b.From, b.To), b.Value, b.IsVacant)),
            ValueComparer.CreateDefault<IReadOnlyList<ShareBasis>>(favorStructuralComparisons: false));
        entity.HasOne<ChargeLine>().WithMany()
            .HasForeignKey(s => new { s.TenantId, s.ChargeLineId }).HasPrincipalKey(l => new { l.TenantId, l.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<Apartment>().WithMany()
            .HasForeignKey(s => new { s.TenantId, s.ApartmentId }).HasPrincipalKey(a => new { a.TenantId, a.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<Tenure>().WithMany()
            .HasForeignKey(s => new { s.TenantId, s.TenureId }).HasPrincipalKey(t => new { t.TenantId, t.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasIndex(s => new { s.TenantId, s.ChargeLineId, s.TenureId }).IsUnique().HasDatabaseName("IX_ChargeLineShare_Tenure");
        entity.ToTable(t => t.HasCheckConstraint("CK_ChargeLineShare_Amounts", "\"Weight\" >= 0 AND \"Share\" >= 0 AND \"Rounding\" >= 0 AND \"Buffer\" >= 0"));

        // Shares never change: the migration adds TR_ChargeLineShare_NoChange.
    }

    private sealed record StoredBasis(DateOnly From, DateOnly To, decimal Value, bool IsVacant);
}

internal sealed class ObligationConfiguration : IEntityTypeConfiguration<Obligation>
{
    public void Configure(EntityTypeBuilder<Obligation> entity)
    {
        entity.ToTable("Obligation", "Charges");
        entity.MapTenantOwned();
        entity.MapEnumAsText(o => o.Kind, nameof(Obligation.Kind));
        entity.MapEnumAsText(o => o.Fund, nameof(Obligation.Fund));
        entity.Property(o => o.AmountRials).HasColumnName("Amount");
        entity.Property(o => o.PaidRials).HasColumnName("PaidAmount");
        entity.Ignore(o => o.Amount);
        entity.Ignore(o => o.Paid);
        entity.HasOne<Tenure>().WithMany()
            .HasForeignKey(o => new { o.TenantId, o.TenureId }).HasPrincipalKey(t => new { t.TenantId, t.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<ChargeLine>().WithMany()
            .HasForeignKey(o => new { o.TenantId, o.ChargeLineId }).HasPrincipalKey(l => new { l.TenantId, l.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasIndex(o => new { o.TenantId, o.ChargeLineId, o.TenureId, o.Kind }).IsUnique().HasDatabaseName("IX_Obligation_Line")
            .HasFilter("\"ChargeLineId\" IS NOT NULL");

        // One opening debt per fund (R-0032 FR-3); corrections may leave cancelled ones.
        entity.HasIndex(o => new { o.TenantId, o.TenureId, o.Fund }).IsUnique().HasDatabaseName("IX_Obligation_Opening")
            .HasFilter("\"Kind\" = 'Opening' AND \"IsCancelled\" = 'false'");
        entity.HasIndex(o => new { o.TenantId, o.TenureId });
        entity.HasIndex(o => new { o.TenantId, o.DueDate });
        entity.ToTable(t =>
        {
            t.HasCheckConstraint(
                "CK_Obligation_Opening", "(\"Kind\" = 'Opening' AND \"ChargeLineId\" IS NULL) OR (\"Kind\" <> 'Opening' AND \"ChargeLineId\" IS NOT NULL)");
            t.HasCheckConstraint("CK_Obligation_Amount", "\"Amount\" > 0");
            t.HasCheckConstraint("CK_Obligation_PaidAmount", "\"PaidAmount\" BETWEEN 0 AND \"Amount\"");
            t.HasCheckConstraint("CK_Obligation_Cancelled", "\"IsCancelled\" = 'false' OR \"PaidAmount\" = 0");
        });
    }
}

/// <summary>An optional amount in whole rials.</summary>
internal sealed class MoneyConverter() : ValueConverter<Money, long>(m => m.Rials, r => Money.FromRials(r));
