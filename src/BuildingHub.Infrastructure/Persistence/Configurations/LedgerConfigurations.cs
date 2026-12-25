using BuildingHub.Domain.Access;
using BuildingHub.Domain.Buildings;
using BuildingHub.Domain.Ledger;
using BuildingHub.Domain.People;
using BuildingHub.Domain.Tenancy;
using BuildingHub.Infrastructure.Access;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BuildingHub.Infrastructure.Persistence.Configurations;

internal sealed class AccountConfiguration : IEntityTypeConfiguration<Account>
{
    public void Configure(EntityTypeBuilder<Account> entity)
    {
        entity.ToTable("Account", "Ledger");
        entity.MapTenantOwned();
        entity.Property(a => a.Code).HasMaxLength(Account.CodeMaxLength).IsRequired();
        entity.Property(a => a.NameFa).HasMaxLength(Account.NameMaxLength).IsRequired();
        entity.Property(a => a.NameEn).HasMaxLength(Account.NameMaxLength).IsRequired();
        entity.MapEnumAsText(a => a.Type, nameof(Account.Type));
        entity.HasIndex(a => new { a.TenantId, a.Code }).IsUnique().HasDatabaseName("IX_Account_Code");
    }
}

internal sealed class FundConfiguration : IEntityTypeConfiguration<Fund>
{
    public void Configure(EntityTypeBuilder<Fund> entity)
    {
        entity.ToTable("Fund", "Ledger");
        entity.MapTenantOwned();
        entity.MapEnumAsText(f => f.Code, nameof(Fund.Code));
        entity.Property(f => f.NameFa).HasMaxLength(Fund.NameMaxLength).IsRequired();
        entity.Property(f => f.NameEn).HasMaxLength(Fund.NameMaxLength).IsRequired();
        entity.HasIndex(f => new { f.TenantId, f.Code }).IsUnique().HasDatabaseName("IX_Fund_Code");
    }
}

internal sealed class FiscalYearConfiguration : IEntityTypeConfiguration<FiscalYear>
{
    public void Configure(EntityTypeBuilder<FiscalYear> entity)
    {
        entity.ToTable("FiscalYear", "Ledger");
        entity.MapTenantOwned();
        entity.MapEnumAsText(y => y.Status, nameof(FiscalYear.Status));
        entity.HasOne<UserAccount>().WithMany().HasForeignKey(y => y.ClosedByUserId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne(y => y.Numbers).WithOne()
            .HasForeignKey<EntryNumberCounter>(c => new { c.TenantId, c.FiscalYearId })
            .HasPrincipalKey<FiscalYear>(y => new { y.TenantId, y.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.ToTable(t =>
        {
            t.HasCheckConstraint("CK_FiscalYear_Dates", "\"EndDate\" >= \"StartDate\"");
            t.HasCheckConstraint(
                "CK_FiscalYear_Closed",
                "(\"Status\" = 'Open' AND \"ClosedAt\" IS NULL AND \"ClosedByUserId\" IS NULL)"
                + " OR (\"Status\" = 'Closed' AND \"ClosedAt\" IS NOT NULL AND \"ClosedByUserId\" IS NOT NULL)");
        });
        entity.HasIndex(y => new { y.TenantId, y.StartDate });
        // Years of a building never overlap: the migration adds EX_FiscalYear_NoOverlap.
    }
}

internal sealed class EntryNumberCounterConfiguration : IEntityTypeConfiguration<EntryNumberCounter>
{
    public void Configure(EntityTypeBuilder<EntryNumberCounter> entity)
    {
        entity.ToTable("EntryNumberCounter", "Ledger");
        entity.HasKey(c => c.FiscalYearId);
        entity.Property(c => c.FiscalYearId).ValueGeneratedNever();
        entity.HasOne<Tenant>().WithMany().HasForeignKey(c => c.TenantId).OnDelete(DeleteBehavior.Restrict);
        entity.ToTable(t => t.HasCheckConstraint("CK_EntryNumberCounter_NextNumber", "\"NextNumber\" >= 1"));
    }
}

internal sealed class OpeningBalancesConfiguration : IEntityTypeConfiguration<OpeningBalances>
{
    public void Configure(EntityTypeBuilder<OpeningBalances> entity)
    {
        entity.ToTable("OpeningBalances", "Ledger");
        entity.MapTenantOwned();
        entity.HasOne<UserAccount>().WithMany().HasForeignKey(o => o.ConfirmedByUserId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<Domain.Treasury.MoneyAccount>().WithMany()
            .HasForeignKey(o => new { o.TenantId, o.BankAccountId }).HasPrincipalKey(a => new { a.TenantId, a.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasMany(o => o.Figures).WithOne()
            .HasForeignKey(f => new { f.TenantId, f.OpeningBalancesId }).HasPrincipalKey(o => new { o.TenantId, o.Id }).OnDelete(DeleteBehavior.Cascade);
        entity.Navigation(o => o.Figures).HasField("_figures");
        entity.Ignore(o => o.BankTotal);

        // The books start once (R-0032).
        entity.HasIndex(o => o.TenantId).IsUnique().HasDatabaseName("IX_OpeningBalances_Building");
        entity.ToTable(t => t.HasCheckConstraint(
            "CK_OpeningBalances_Confirmed",
            "(\"ConfirmedAt\" IS NULL AND \"ConfirmedByUserId\" IS NULL AND \"BankAccountId\" IS NULL)"
            + " OR (\"ConfirmedAt\" IS NOT NULL AND \"ConfirmedByUserId\" IS NOT NULL)"));
    }
}

internal sealed class OpeningFigureConfiguration : IEntityTypeConfiguration<OpeningFigure>
{
    public void Configure(EntityTypeBuilder<OpeningFigure> entity)
    {
        entity.ToTable("OpeningFigure", "Ledger");
        entity.MapTenantOwned();
        entity.MapEnumAsText(f => f.Kind, nameof(OpeningFigure.Kind));
        entity.MapEnumAsText(f => f.Fund, nameof(OpeningFigure.Fund));
        entity.Property(f => f.AmountRials).HasColumnName("Amount");
        entity.Ignore(f => f.Amount);
        entity.Ignore(f => f.Key);
        entity.HasOne<Tenure>().WithMany()
            .HasForeignKey(f => new { f.TenantId, f.TenureId }).HasPrincipalKey(t => new { t.TenantId, t.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<ManagementTerm>().WithMany()
            .HasForeignKey(f => new { f.TenantId, f.ManagementTermId }).HasPrincipalKey(t => new { t.TenantId, t.Id }).OnDelete(DeleteBehavior.Restrict);

        // One figure of a kind per fund and tenure or term. The engines treat nulls in unique indexes differently.
        entity.HasIndex(f => new { f.TenantId, f.Kind, f.Fund, f.TenureId }).IsUnique().HasDatabaseName("IX_OpeningFigure_Tenure")
            .HasFilter("\"TenureId\" IS NOT NULL");
        entity.HasIndex(f => new { f.TenantId, f.Fund, f.ManagementTermId }).IsUnique().HasDatabaseName("IX_OpeningFigure_Term")
            .HasFilter("\"ManagementTermId\" IS NOT NULL");
        entity.HasIndex(f => new { f.TenantId, f.Kind, f.Fund }).IsUnique().HasDatabaseName("IX_OpeningFigure_Money")
            .HasFilter("\"TenureId\" IS NULL AND \"ManagementTermId\" IS NULL");
        entity.ToTable(t =>
        {
            t.HasCheckConstraint("CK_OpeningFigure_Amount", "\"Amount\" > 0");
            t.HasCheckConstraint("CK_OpeningFigure_OwedSince", "\"OwedSince\" IS NULL OR \"Kind\" = 'Debt'");
            t.HasCheckConstraint(
                "CK_OpeningFigure_Owner",
                "(\"Kind\" IN ('Bank', 'CashBox') AND \"TenureId\" IS NULL AND \"ManagementTermId\" IS NULL)"
                + " OR (\"Kind\" IN ('Debt', 'Credit') AND \"TenureId\" IS NOT NULL AND \"ManagementTermId\" IS NULL)"
                + " OR (\"Kind\" = 'OwedToManager' AND \"TenureId\" IS NULL AND \"ManagementTermId\" IS NOT NULL)");
        });
    }
}

internal sealed class JournalEntryConfiguration : IEntityTypeConfiguration<JournalEntry>
{
    public void Configure(EntityTypeBuilder<JournalEntry> entity)
    {
        entity.ToTable("JournalEntry", "Ledger");
        entity.HasKey(e => e.Id);
        entity.Property(e => e.Id).UseIdentityByDefaultColumn();
        entity.HasAlternateKey(e => new { e.TenantId, e.Id }).HasName("AK_JournalEntry_TenantId_Id");
        entity.HasOne<Tenant>().WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Restrict);
        entity.MapEnumAsText(e => e.Kind, nameof(JournalEntry.Kind));
        entity.Property(e => e.Description).HasMaxLength(JournalEntry.DescriptionMaxLength).IsRequired();
        entity.Property(e => e.SourceType).HasMaxLength(JournalEntry.SourceTypeMaxLength);
        entity.HasOne<FiscalYear>().WithMany()
            .HasForeignKey(e => new { e.TenantId, e.FiscalYearId }).HasPrincipalKey(y => new { y.TenantId, y.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<JournalEntry>().WithMany()
            .HasForeignKey(e => new { e.TenantId, e.ReversesEntryId }).HasPrincipalKey(e => new { e.TenantId, e.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<ManagementTerm>().WithMany()
            .HasForeignKey(e => new { e.TenantId, e.ManagementTermId }).HasPrincipalKey(t => new { t.TenantId, t.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<UserAccount>().WithMany().HasForeignKey(e => e.PostedByUserId).OnDelete(DeleteBehavior.Restrict);
        entity.HasMany(e => e.Lines).WithOne()
            .HasForeignKey(l => new { l.TenantId, l.JournalEntryId }).HasPrincipalKey(e => new { e.TenantId, e.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.Navigation(e => e.Lines).HasField("_lines");
        entity.ToTable(t =>
        {
            t.HasCheckConstraint("CK_JournalEntry_Number", "\"Number\" >= 1");
            t.HasCheckConstraint(
                "CK_JournalEntry_Reverses",
                "(\"Kind\" = 'Reversal' AND \"ReversesEntryId\" IS NOT NULL) OR (\"Kind\" <> 'Reversal' AND \"ReversesEntryId\" IS NULL)");
            t.HasCheckConstraint(
                "CK_JournalEntry_Source",
                "(\"SourceType\" IS NULL AND \"SourceId\" IS NULL) OR (\"SourceType\" IS NOT NULL AND \"SourceId\" IS NOT NULL)");
        });

        // Numbers are unique within a year, and an entry is reversed once (R-0007 FR-3, FR-4).
        entity.HasIndex(e => new { e.TenantId, e.FiscalYearId, e.Number }).IsUnique().HasDatabaseName("IX_JournalEntry_Number");
        entity.HasIndex(e => new { e.TenantId, e.ReversesEntryId }).IsUnique().HasDatabaseName("IX_JournalEntry_ReversesEntryId")
            .HasFilter("\"ReversesEntryId\" IS NOT NULL");
        entity.HasIndex(e => new { e.TenantId, e.EntryDate });
        // The migration adds the triggers: an entry never changes, balances within each fund and falls in an open year.
    }
}

internal sealed class JournalLineConfiguration : IEntityTypeConfiguration<JournalLine>
{
    public void Configure(EntityTypeBuilder<JournalLine> entity)
    {
        entity.ToTable("JournalLine", "Ledger");
        entity.HasKey(l => l.Id);
        entity.Property(l => l.Id).UseIdentityByDefaultColumn();
        entity.HasOne<Tenant>().WithMany().HasForeignKey(l => l.TenantId).OnDelete(DeleteBehavior.Restrict);
        entity.Property(l => l.DebitRials).HasColumnName("Debit");
        entity.Property(l => l.CreditRials).HasColumnName("Credit");
        entity.Ignore(l => l.Debit);
        entity.Ignore(l => l.Credit);
        entity.HasOne<Account>().WithMany()
            .HasForeignKey(l => new { l.TenantId, l.AccountId }).HasPrincipalKey(a => new { a.TenantId, a.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<Fund>().WithMany()
            .HasForeignKey(l => new { l.TenantId, l.FundId }).HasPrincipalKey(f => new { f.TenantId, f.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<Tenure>().WithMany()
            .HasForeignKey(l => new { l.TenantId, l.TenureId }).HasPrincipalKey(t => new { t.TenantId, t.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<ManagementTerm>().WithMany()
            .HasForeignKey(l => new { l.TenantId, l.ManagementTermId }).HasPrincipalKey(t => new { t.TenantId, t.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<Block>().WithMany()
            .HasForeignKey(l => new { l.TenantId, l.BlockId }).HasPrincipalKey(b => new { b.TenantId, b.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<Domain.Treasury.MoneyAccount>().WithMany()
            .HasForeignKey(l => new { l.TenantId, l.MoneyAccountId }).HasPrincipalKey(a => new { a.TenantId, a.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.ToTable(t => t.HasCheckConstraint(
            "CK_JournalLine_DebitXorCredit", "(\"Debit\" > 0 AND \"Credit\" = 0) OR (\"Credit\" > 0 AND \"Debit\" = 0)"));
        BalanceIndex(entity);
    }

    /// <summary>The index balances are summed from; <see cref="BuildingHubDbContext"/> includes the amounts, which each
    /// engine's provider does its own way.</summary>
    public static IndexBuilder<JournalLine> BalanceIndex(EntityTypeBuilder<JournalLine> entity) =>
        entity.HasIndex(l => new { l.TenantId, l.AccountId, l.FundId });
}
