using System.Linq.Expressions;
using BuildingHub.Application.Charges;
using BuildingHub.Application.Treasury;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Buildings;
using BuildingHub.Domain.Charges;
using BuildingHub.Domain.Files;
using BuildingHub.Domain.Ledger;
using BuildingHub.Domain.People;
using BuildingHub.Domain.Rules;
using BuildingHub.Domain.Treasury;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BuildingHub.Infrastructure.Persistence.Configurations;

internal sealed class CostCategoryConfiguration : IEntityTypeConfiguration<CostCategory>
{
    public void Configure(EntityTypeBuilder<CostCategory> entity)
    {
        entity.ToTable("CostCategory", "Charges");
        entity.MapTenantOwned();
        entity.Property(c => c.NameFa).HasMaxLength(CostCategory.NameMaxLength).IsRequired();
        entity.Property(c => c.NameEn).HasMaxLength(CostCategory.NameMaxLength).IsRequired();
        entity.MapEnumAsText(c => c.Payer, nameof(CostCategory.Payer));
        entity.MapEnumAsText(c => c.Fund, nameof(CostCategory.Fund));
        entity.MapEnumAsText(c => c.Vacancy, nameof(CostCategory.Vacancy));
        entity.Property(c => c.VacancyPercent).HasPrecision(5, 2);
        entity.HasOne<Account>().WithMany()
            .HasForeignKey(c => new { c.TenantId, c.IncomeAccountId }).HasPrincipalKey(a => new { a.TenantId, a.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<Account>().WithMany()
            .HasForeignKey(c => new { c.TenantId, c.ExpenseAccountId }).HasPrincipalKey(a => new { a.TenantId, a.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasIndex(c => new { c.TenantId, c.NameFa }).IsUnique().HasDatabaseName(CostCategories.NameFaIndex);
        entity.HasIndex(c => new { c.TenantId, c.NameEn }).IsUnique().HasDatabaseName(CostCategories.NameEnIndex);
        entity.ToTable(t =>
        {
            t.HasCheckConstraint("CK_CostCategory_Accounts", "\"IncomeAccountId\" IS NOT NULL OR \"ExpenseAccountId\" IS NOT NULL");
            t.HasCheckConstraint(
                "CK_CostCategory_VacancyPercent",
                "(\"Vacancy\" = 'Percentage' AND \"VacancyPercent\" IS NOT NULL AND \"VacancyPercent\" > 0 AND \"VacancyPercent\" < 100)"
                + " OR (\"Vacancy\" <> 'Percentage' AND \"VacancyPercent\" IS NULL)");
        });
    }
}

internal sealed class BankConfiguration : IEntityTypeConfiguration<Bank>
{
    public void Configure(EntityTypeBuilder<Bank> entity)
    {
        entity.ToTable("Bank", "Treasury");
        entity.MapTracked();
        entity.Property(b => b.NameFa).HasMaxLength(Bank.NameMaxLength).IsRequired();
        entity.Property(b => b.NameEn).HasMaxLength(Bank.NameMaxLength).IsRequired();
        entity.MapMoney(b => b.MaxReserve);
        entity.HasIndex(b => b.NameFa).IsUnique().HasDatabaseName("IX_Bank_NameFa");
        entity.HasIndex(b => b.NameEn).IsUnique().HasDatabaseName("IX_Bank_NameEn");
        entity.ToTable(t => t.HasCheckConstraint("CK_Bank_MaxReserve", "\"MaxReserve\" >= 0"));
    }
}

internal sealed class MoneyAccountConfiguration : IEntityTypeConfiguration<MoneyAccount>
{
    public void Configure(EntityTypeBuilder<MoneyAccount> entity)
    {
        entity.ToTable("MoneyAccount", "Treasury");
        entity.MapTenantOwned();
        entity.MapEnumAsText(a => a.Kind, nameof(MoneyAccount.Kind));
        entity.HasOne<Bank>().WithMany().HasForeignKey(a => a.BankId).OnDelete(DeleteBehavior.Restrict);
        entity.Property(a => a.BranchName).HasMaxLength(MoneyAccount.BranchNameMaxLength);
        entity.Property(a => a.BranchCode).HasMaxLength(MoneyAccount.BranchCodeMaxLength);
        entity.Property(a => a.HolderNames).HasMaxLength(MoneyAccount.HolderNamesMaxLength).IsRequired();
        entity.MapMoney(a => a.Reserve);
        entity.MapMoney(a => a.OpeningBankBalance);
        entity.MapMoney(a => a.OpeningPersonalBalance);
        entity.Ignore(a => a.Holders);
        entity.Ignore(a => a.OpeningBuildingBalance);
        entity.Ignore(a => a.IsOpen);

        // One bank account and one cash box in use (R-0012 FR-4, AC-2).
        entity.HasIndex(a => new { a.TenantId, a.Kind }).IsUnique().HasFilter("\"ActiveTo\" IS NULL").HasDatabaseName(BankAccounts.OpenIndex);
        entity.ToTable(t =>
        {
            t.HasCheckConstraint("CK_MoneyAccount_Bank", "(\"Kind\" = 'Bank' AND \"BankId\" IS NOT NULL) OR (\"Kind\" = 'CashBox' AND \"BankId\" IS NULL AND \"ActiveTo\" IS NULL)");
            t.HasCheckConstraint("CK_MoneyAccount_Dates", "\"ActiveTo\" IS NULL OR \"ActiveTo\" >= \"ActiveFrom\"");
            t.HasCheckConstraint("CK_MoneyAccount_Reserve", "\"Reserve\" >= 0");
        });
    }
}

internal sealed class MoneyAccountNumberConfiguration : IEntityTypeConfiguration<MoneyAccountNumber>
{
    public void Configure(EntityTypeBuilder<MoneyAccountNumber> entity)
    {
        entity.ToTable("MoneyAccountNumber", "Treasury");
        entity.MapTenantOwned();
        entity.MapEnumAsText(n => n.Kind, nameof(MoneyAccountNumber.Kind));
        entity.MapBankNumber(n => n.LookupKey, n => n.Value, n => n.Last4);
        entity.HasOne<MoneyAccount>().WithMany()
            .HasForeignKey(n => new { n.TenantId, n.MoneyAccountId }).HasPrincipalKey(a => new { a.TenantId, a.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasIndex(n => new { n.TenantId, n.MoneyAccountId, n.Kind }).IsUnique().HasDatabaseName("IX_MoneyAccountNumber_Kind");
    }
}

internal sealed class PaidToConfiguration : IEntityTypeConfiguration<PaidTo>
{
    public void Configure(EntityTypeBuilder<PaidTo> entity)
    {
        entity.ToTable("PaidTo", "Treasury");
        entity.MapTenantOwned();
        entity.MapEnumAsText(p => p.Kind, nameof(PaidTo.Kind));
        entity.MapBankNumber(p => p.LookupKey, p => p.Value, p => p.Last4);
        entity.Property(p => p.BankName).HasMaxLength(PaymentDetail.BankNameMaxLength);
        entity.Property(p => p.HolderName).HasMaxLength(PaymentDetail.HolderNameMaxLength).IsRequired();
    }
}

internal sealed class ExpenseConfiguration : IEntityTypeConfiguration<Expense>
{
    public void Configure(EntityTypeBuilder<Expense> entity)
    {
        entity.ToTable("Expense", "Treasury");
        entity.MapTenantOwned();
        entity.MapRecord(e => new { e.TenantId, e.JournalEntryId });
        entity.MapMoney(e => e.Amount);
        entity.MapEnumAsText(e => e.Fund, nameof(Expense.Fund));
        entity.MapEnumAsText(e => e.PaidFrom, nameof(Expense.PaidFrom));
        entity.Property(e => e.Description).HasMaxLength(JournalEntry.DescriptionMaxLength).IsRequired();
        entity.Property(e => e.PayeeName).HasMaxLength(Expense.PayeeNameMaxLength);
        entity.HasOne<CostCategory>().WithMany()
            .HasForeignKey(e => new { e.TenantId, e.CategoryId }).HasPrincipalKey(c => new { c.TenantId, c.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<Block>().WithMany()
            .HasForeignKey(e => new { e.TenantId, e.BlockId }).HasPrincipalKey(b => new { b.TenantId, b.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<BuildingParty>().WithMany()
            .HasForeignKey(e => new { e.TenantId, e.ProviderId }).HasPrincipalKey(p => new { p.TenantId, p.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<PaidTo>().WithMany()
            .HasForeignKey(e => new { e.TenantId, e.PaidToId }).HasPrincipalKey(p => new { p.TenantId, p.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasIndex(e => new { e.TenantId, e.Date });
        entity.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Expense_Amount", "\"Amount\" > 0");
            t.HasCheckConstraint("CK_Expense_Payee", "(\"ProviderId\" IS NULL AND \"PayeeName\" IS NOT NULL AND \"PaidToId\" IS NULL) OR (\"ProviderId\" IS NOT NULL AND \"PayeeName\" IS NULL)");
        });
    }
}

internal sealed class OtherIncomeConfiguration : IEntityTypeConfiguration<OtherIncome>
{
    public void Configure(EntityTypeBuilder<OtherIncome> entity)
    {
        entity.ToTable("OtherIncome", "Treasury");
        entity.MapTenantOwned();
        entity.MapRecord(i => new { i.TenantId, i.JournalEntryId });
        entity.MapMoney(i => i.Amount);
        entity.MapEnumAsText(i => i.Fund, nameof(OtherIncome.Fund));
        entity.MapEnumAsText(i => i.ReceivedIn, nameof(OtherIncome.ReceivedIn));
        entity.Property(i => i.Description).HasMaxLength(JournalEntry.DescriptionMaxLength).IsRequired();
        entity.HasOne<Account>().WithMany()
            .HasForeignKey(i => new { i.TenantId, i.AccountId }).HasPrincipalKey(a => new { a.TenantId, a.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<Block>().WithMany()
            .HasForeignKey(i => new { i.TenantId, i.BlockId }).HasPrincipalKey(b => new { b.TenantId, b.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasIndex(i => new { i.TenantId, i.Date });
        entity.ToTable(t => t.HasCheckConstraint("CK_OtherIncome_Amount", "\"Amount\" > 0"));
    }
}

internal sealed class TransferConfiguration : IEntityTypeConfiguration<Transfer>
{
    public void Configure(EntityTypeBuilder<Transfer> entity)
    {
        entity.ToTable("Transfer", "Treasury");
        entity.MapTenantOwned();
        entity.MapRecord(t => new { t.TenantId, t.JournalEntryId });
        entity.MapMoney(t => t.Amount);
        entity.MapEnumAsText(t => t.Kind, nameof(Transfer.Kind));
        entity.HasOne<Decision>().WithMany()
            .HasForeignKey(t => new { t.TenantId, t.DecisionId }).HasPrincipalKey(d => new { d.TenantId, d.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.ToTable(t =>
        {
            // A replaced account may have had nothing in sum, or less.
            t.HasCheckConstraint("CK_Transfer_Amount", "\"Amount\" > 0 OR \"Kind\" = 'AccountReplacement'");
            t.HasCheckConstraint("CK_Transfer_Decision", "(\"Kind\" = 'BetweenFunds' AND \"DecisionId\" IS NOT NULL) OR (\"Kind\" <> 'BetweenFunds' AND \"DecisionId\" IS NULL)");
        });
    }
}

internal sealed class ManagerReimbursementConfiguration : IEntityTypeConfiguration<ManagerReimbursement>
{
    public void Configure(EntityTypeBuilder<ManagerReimbursement> entity)
    {
        entity.ToTable("ManagerReimbursement", "Treasury");
        entity.MapTenantOwned();
        entity.MapRecord(r => new { r.TenantId, r.JournalEntryId });
        entity.MapMoney(r => r.Amount);
        entity.MapEnumAsText(r => r.PaidFrom, nameof(ManagerReimbursement.PaidFrom));
        entity.HasOne<ManagementTerm>().WithMany()
            .HasForeignKey(r => new { r.TenantId, r.ManagementTermId }).HasPrincipalKey(t => new { t.TenantId, t.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<PaidTo>().WithMany()
            .HasForeignKey(r => new { r.TenantId, r.PaidToId }).HasPrincipalKey(p => new { p.TenantId, p.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.ToTable(t =>
        {
            t.HasCheckConstraint("CK_ManagerReimbursement_Amount", "\"Amount\" > 0");
            t.HasCheckConstraint("CK_ManagerReimbursement_PaidTo", "(\"PaidFrom\" = 'Bank' AND \"PaidToId\" IS NOT NULL) OR (\"PaidFrom\" = 'CashBox' AND \"PaidToId\" IS NULL)");
        });
    }
}

internal sealed class ExpenseFileConfiguration : IEntityTypeConfiguration<ExpenseFile>
{
    public void Configure(EntityTypeBuilder<ExpenseFile> entity)
    {
        entity.ToTable("ExpenseFile", "Treasury");
        entity.MapTenantOwned();
        entity.HasOne<Expense>().WithMany()
            .HasForeignKey(f => new { f.TenantId, f.ExpenseId }).HasPrincipalKey(e => new { e.TenantId, e.Id }).OnDelete(DeleteBehavior.Restrict);

        // A file has one owner, and an owned file cannot be deleted (R-0017 FR-5).
        entity.HasOne<StoredFile>().WithMany().HasForeignKey(f => f.FileId).OnDelete(DeleteBehavior.Restrict);
        entity.HasIndex(f => f.FileId).IsUnique();
    }
}

internal sealed class OtherIncomeFileConfiguration : IEntityTypeConfiguration<OtherIncomeFile>
{
    public void Configure(EntityTypeBuilder<OtherIncomeFile> entity)
    {
        entity.ToTable("OtherIncomeFile", "Treasury");
        entity.MapTenantOwned();
        entity.HasOne<OtherIncome>().WithMany()
            .HasForeignKey(f => new { f.TenantId, f.OtherIncomeId }).HasPrincipalKey(i => new { i.TenantId, i.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<StoredFile>().WithMany().HasForeignKey(f => f.FileId).OnDelete(DeleteBehavior.Restrict);
        entity.HasIndex(f => f.FileId).IsUnique();
    }
}

internal static class TreasuryMapping
{
    /// <summary>The entry of a record. It is null only inside the transaction that records it, because the entry names the
    /// record and never changes afterwards.</summary>
    public static void MapRecord<T>(this EntityTypeBuilder<T> entity, Expression<Func<T, object?>> entry)
        where T : class, ITreasuryRecord
    {
        entity.HasOne<JournalEntry>().WithMany().HasForeignKey(entry).HasPrincipalKey(e => new { e.TenantId, e.Id }).OnDelete(DeleteBehavior.Restrict);
        entity.HasIndex(entry).IsUnique().HasFilter("\"JournalEntryId\" IS NOT NULL").HasDatabaseName($"IX_{typeof(T).Name}_JournalEntryId");
    }

    /// <summary>A stored bank number: the number, or the hexadecimal HMAC-SHA256 of it; the encrypted value is longer.</summary>
    public static void MapBankNumber<T>(
        this EntityTypeBuilder<T> entity, Expression<Func<T, string>> lookupKey, Expression<Func<T, string>> value, Expression<Func<T, string>> last4)
        where T : class, IHoldsBankNumber
    {
        entity.Property(lookupKey).HasMaxLength(64).IsRequired();
        entity.Property(value).HasMaxLength(500).IsRequired();
        entity.Property(last4).HasMaxLength(4).IsRequired();
    }
}
