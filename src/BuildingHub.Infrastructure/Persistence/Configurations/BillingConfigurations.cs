using BuildingHub.Domain.Billing;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Files;
using BuildingHub.Domain.Support;
using BuildingHub.Infrastructure.Access;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BuildingHub.Infrastructure.Persistence.Configurations;

internal sealed class BillingSettingsConfiguration : IEntityTypeConfiguration<BillingSettings>
{
    public void Configure(EntityTypeBuilder<BillingSettings> entity)
    {
        entity.ToTable("BillingSettings", "Billing");
        entity.MapTracked();
        entity.MapEnumAsText(s => s.MonthBasis, nameof(BillingSettings.MonthBasis));
        entity.Property(s => s.TrialDays).HasDefaultValue(BillingSettings.DefaultTrialDays);
        entity.Property(s => s.GraceDays).HasDefaultValue(BillingSettings.DefaultGraceDays);
        entity.Property(s => s.DepositIban).HasMaxLength(26).IsUnicode(false);
        entity.Property(s => s.DepositAccountHolder).HasMaxLength(BillingSettings.MaxAccountHolderLength);

        // One row, created by the migration.
        entity.ToTable(t => t.HasCheckConstraint("CK_BillingSettings_Single", "\"Id\" = 1"));
        entity.ToTable(t => t.HasCheckConstraint("CK_BillingSettings_TrialDays", $"\"TrialDays\" BETWEEN 0 AND {BillingSettings.MaxTrialDays}"));
        entity.ToTable(t => t.HasCheckConstraint("CK_BillingSettings_GraceDays", $"\"GraceDays\" BETWEEN 0 AND {BillingSettings.MaxGraceDays}"));
        entity.ToTable(t => t.HasCheckConstraint(
            "CK_BillingSettings_DepositAccount", "(\"DepositIban\" IS NULL AND \"DepositAccountHolder\" IS NULL) OR (\"DepositIban\" IS NOT NULL AND \"DepositAccountHolder\" IS NOT NULL)"));
        entity.ToTable(t => t.HasCheckConstraint(
            "CK_BillingSettings_FreeBelowApartments", $"\"FreeBelowApartments\" IS NULL OR \"FreeBelowApartments\" BETWEEN 1 AND {BillingSettings.MaxFreeBelow}"));
    }
}

internal sealed class SubscriptionPriceConfiguration : IEntityTypeConfiguration<SubscriptionPrice>
{
    public void Configure(EntityTypeBuilder<SubscriptionPrice> entity)
    {
        entity.ToTable("SubscriptionPrice", "Billing");
        entity.MapTracked();
        entity.MapEnumAsText(p => p.Kind, nameof(SubscriptionPrice.Kind));
        entity.MapMoney(p => p.PricePerApartmentMonth);
        entity.HasOne<UserAccount>().WithMany().HasForeignKey(p => p.SetByUserId).OnDelete(DeleteBehavior.Restrict);
        entity.ToTable(t => t.HasCheckConstraint(
            "CK_SubscriptionPrice_Price",
            $"\"PricePerApartmentMonth\" BETWEEN 0 AND {SubscriptionPrice.MaxPricePerApartmentMonth}"));

        // One price per kind and day; a second change on the same day replaces the first.
        entity.HasIndex(p => new { p.Kind, p.EffectiveFrom }).IsUnique();
    }
}

internal sealed class SubscriptionConfiguration : IEntityTypeConfiguration<Subscription>
{
    public void Configure(EntityTypeBuilder<Subscription> entity)
    {
        entity.ToTable("Subscription", "Billing");
        entity.MapTenantOwned();

        // One subscription per building.
        entity.HasIndex(s => s.TenantId).IsUnique();
        entity.ToTable(t => t.HasCheckConstraint(
            "CK_Subscription_Trial",
            "(\"TrialStartedOn\" IS NULL AND \"TrialEndsOn\" IS NULL) OR (\"TrialStartedOn\" IS NOT NULL AND \"TrialEndsOn\" IS NOT NULL)"));
        entity.ToTable(t => t.HasCheckConstraint(
            "CK_Subscription_Reminder",
            "(\"RemindedFor\" IS NULL AND \"RemindedDaysBefore\" IS NULL) OR (\"RemindedFor\" IS NOT NULL AND \"RemindedDaysBefore\" IS NOT NULL)"));
    }
}

internal sealed class SubscriptionClaimConfiguration : IEntityTypeConfiguration<SubscriptionClaim>
{
    public void Configure(EntityTypeBuilder<SubscriptionClaim> entity)
    {
        entity.ToTable("SubscriptionClaim", "Billing");
        entity.MapTenantOwned();
        entity.MapEnumAsText(c => c.Kind, nameof(SubscriptionClaim.Kind));
        entity.MapEnumAsText(c => c.State, nameof(SubscriptionClaim.State));
        entity.MapMoney(c => c.PricePerApartmentMonth);
        entity.MapMoney(c => c.Fee);
        entity.MapMoney(c => c.Amount);
        entity.Property(c => c.Reference).HasMaxLength(SubscriptionClaim.ReferenceMaxLength).IsRequired();
        entity.Property(c => c.Note).HasMaxLength(SubscriptionClaim.NoteMaxLength);
        entity.Property(c => c.Reason).HasMaxLength(SubscriptionClaim.ReasonMaxLength);
        entity.Ignore(c => c.IsOpen);
        entity.HasOne<UserAccount>().WithMany().HasForeignKey(c => c.RegisteredByUserId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<UserAccount>().WithMany().HasForeignKey(c => c.DecidedByUserId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<Ticket>().WithMany()
            .HasForeignKey(c => new { c.TenantId, c.TicketId }).HasPrincipalKey(t => new { t.TenantId, t.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.ToTable(t => t.HasCheckConstraint("CK_SubscriptionClaim_Amounts", "\"Amount\" > 0 AND \"Fee\" >= 0 AND \"ApartmentCount\" >= 0"));
        entity.ToTable(t => t.HasCheckConstraint(
            "CK_SubscriptionClaim_Decision",
            "(\"State\" IN ('Submitted', 'NeedsInformation') AND \"DecidedAt\" IS NULL AND \"DecidedByUserId\" IS NULL)"
            + " OR (\"State\" IN ('Accepted', 'Rejected') AND \"DecidedAt\" IS NOT NULL AND \"DecidedByUserId\" IS NOT NULL)"));
        entity.ToTable(t => t.HasCheckConstraint("CK_SubscriptionClaim_Reason", "\"State\" <> 'Rejected' OR \"Reason\" IS NOT NULL"));

        // One open claim per building; a ticket has at most one claim.
        entity.HasIndex(c => c.TenantId).IsUnique().HasDatabaseName("IX_SubscriptionClaim_Open")
            .HasFilter("\"State\" IN ('Submitted', 'NeedsInformation')");
        entity.HasIndex(c => new { c.TenantId, c.TicketId }).IsUnique();
        entity.HasIndex(c => c.RegisteredAt);

        // The receipt is evidence: its foreign key keeps the file from being deleted (R-0017 FR-5).
        entity.HasOne<StoredFile>().WithMany().HasForeignKey(c => c.ReceiptFileId).OnDelete(DeleteBehavior.Restrict);
        entity.HasIndex(c => c.ReceiptFileId).IsUnique().HasFilter("\"ReceiptFileId\" IS NOT NULL");
    }
}

internal sealed class SubscriptionPeriodConfiguration : IEntityTypeConfiguration<SubscriptionPeriod>
{
    public void Configure(EntityTypeBuilder<SubscriptionPeriod> entity)
    {
        entity.ToTable("SubscriptionPeriod", "Billing");
        entity.MapTenantOwned();
        entity.MapEnumAsText(p => p.Kind, nameof(SubscriptionPeriod.Kind));
        entity.MapMoney(p => p.Fee);
        entity.MapMoney(p => p.Amount);
        entity.HasOne<SubscriptionClaim>().WithMany()
            .HasForeignKey(p => new { p.TenantId, p.ClaimId }).HasPrincipalKey(c => new { c.TenantId, c.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<UserAccount>().WithMany().HasForeignKey(p => p.AcceptedByUserId).OnDelete(DeleteBehavior.Restrict);
        entity.ToTable(t => t.HasCheckConstraint("CK_SubscriptionPeriod_Dates", "\"EndsOn\" >= \"StartsOn\""));

        // A claim buys one period; a building's periods in order.
        entity.HasIndex(p => new { p.TenantId, p.ClaimId }).IsUnique();
        entity.HasIndex(p => new { p.TenantId, p.StartsOn }).IsUnique();
    }
}

internal static class MoneyMapping
{
    /// <summary>Money as whole rials in a <c>bigint</c> column (docs/database/README.md).</summary>
    public static void MapMoney<T>(this EntityTypeBuilder<T> entity, System.Linq.Expressions.Expression<Func<T, Money>> property)
        where T : class =>
        entity.Property(property).HasConversion(m => m.Rials, r => Money.FromRials(r));
}
