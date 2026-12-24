using BuildingHub.Domain.Common;
using BuildingHub.Domain.Ledger;
using BuildingHub.Domain.People;

namespace BuildingHub.Domain.Treasury;

/// <summary>What an expense was paid from (R-0012 FR-1).</summary>
public enum PaidFrom
{
    Bank,
    CashBox,

    /// <summary>The manager's own pocket: the building owes it to them (FR-2).</summary>
    Manager,
}

/// <summary>What a transfer moves money between.</summary>
public enum TransferKind
{
    /// <summary>From the cash box into the bank (R-0011 FR-6).</summary>
    CashDeposit,

    /// <summary>From one fund to another, with a decision (R-0007 FR-8).</summary>
    BetweenFunds,

    /// <summary>From a replaced bank account to the new one (R-0012 FR-4).</summary>
    AccountReplacement,
}

/// <summary>A record that moved money: it has one journal entry, which names it as its source.</summary>
public interface ITreasuryRecord
{
    long Id { get; }

    long? JournalEntryId { get; }

    void PostedAs(long journalEntryId);
}

/// <summary>Checks shared by the records of the treasury.</summary>
public static class TreasuryRules
{
    /// <summary>Checks the day and the amount of a record: money moved on a day that has come.</summary>
    public static void CheckDayAndAmount(DateOnly date, DateOnly today, long rials, List<DomainError> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (date > today)
        {
            errors.Add(new DomainError(PeopleErrors.OutOfRange, "date"));
        }

        CheckAmount(rials, "amount", errors);
    }

    public static void CheckAmount(long rials, string field, List<DomainError> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (rials <= 0)
        {
            errors.Add(new DomainError(MustBePositive, field));
        }
        else if (rials > JournalLine.MaxAmount.Rials)
        {
            errors.Add(new DomainError(PeopleErrors.OutOfRange, field));
        }
    }

    private const string MustBePositive = Buildings.BuildingErrors.MustBePositive;
}

/// <summary>Money the building spent (<c>Treasury.Expense</c>, R-0012 FR-1). It is posted in the transaction that records
/// it and never changes; a wrong one is reversed, which its journal entry shows, and recorded again.</summary>
public sealed class Expense : TrackedEntity, ITenantOwned, ITreasuryRecord
{
    public const int PayeeNameMaxLength = BuildingParty.LegalNameMaxLength;

    private Expense()
    {
        Description = "";
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public DateOnly Date { get; private set; }

    /// <summary>The account of the category says whether the expense is operational, capital or exceptional.</summary>
    public long CategoryId { get; private set; }

    public FundCode Fund { get; private set; }

    /// <summary>The block it is for, or null for the whole building (R-0028 FR-6).</summary>
    public long? BlockId { get; private set; }

    public Money Amount { get; private set; }

    public string Description { get; private set; }

    public PaidFrom PaidFrom { get; private set; }

    /// <summary>The provider paid, or null when <see cref="PayeeName"/> names a one-off payee (R-0027 FR-5).</summary>
    public long? ProviderId { get; private set; }

    public string? PayeeName { get; private set; }

    /// <summary>The provider's payment detail as it was, or null when none was used.</summary>
    public long? PaidToId { get; private set; }

    /// <summary>Its entry; null only while the record is being saved, because the entry names the record.</summary>
    public long? JournalEntryId { get; private set; }

    /// <summary>Checks what does not need the database.</summary>
    public static Result<Expense> Create(
        DateOnly date, DateOnly today, long categoryId, FundCode fund, long? blockId, long rials, string? description, PaidFrom paidFrom, long? providerId, string? payeeName)
    {
        var errors = new List<DomainError>();
        TreasuryRules.CheckDayAndAmount(date, today, rials, errors);
        if (!Enum.IsDefined(fund))
        {
            errors.Add(new DomainError(TextRules.InvalidFormat, "fund"));
        }

        if (!Enum.IsDefined(paidFrom))
        {
            errors.Add(new DomainError(TextRules.InvalidFormat, "paidFrom"));
        }

        var text = TextRules.RequiredText(description, JournalEntry.DescriptionMaxLength, "description", errors);
        string? payee = null;
        if (providerId is null)
        {
            payee = TextRules.RequiredText(payeeName, PayeeNameMaxLength, "payeeName", errors);
        }
        else if (!string.IsNullOrWhiteSpace(payeeName))
        {
            errors.Add(new DomainError(PeopleErrors.NotApplicable, "payeeName"));
        }

        return errors.Count > 0
            ? Result.Failure<Expense>(errors)
            : new Expense
            {
                Date = date,
                CategoryId = categoryId,
                Fund = fund,
                BlockId = blockId,
                Amount = Money.FromRials(rials),
                Description = text,
                PaidFrom = paidFrom,
                ProviderId = providerId,
                PayeeName = payee,
            };
    }

    /// <summary>The entry of the standard table: the category's account against the bank, the cash box or what the building
    /// owes the manager of <paramref name="managementTermId"/>.</summary>
    public JournalEntryDraft Draft(string expenseAccount, long managementTermId)
    {
        var credit = PaidFrom switch
        {
            PaidFrom.Bank => JournalLineDraft.Credit(ChartOfAccounts.Bank, Fund, Amount, blockId: BlockId),
            PaidFrom.CashBox => JournalLineDraft.Credit(ChartOfAccounts.CashBox, Fund, Amount, blockId: BlockId),
            _ => JournalLineDraft.Credit(ChartOfAccounts.PayableToManager, Fund, Amount, managementTermId: managementTermId, blockId: BlockId),
        };
        return new JournalEntryDraft(Date, JournalEntryKind.Expense, Description, [JournalLineDraft.Debit(expenseAccount, Fund, Amount, blockId: BlockId), credit]);
    }

    public void PaidTo(long paidToId) => PaidToId = paidToId;

    public void PostedAs(long journalEntryId) => JournalEntryId = journalEntryId;

    /// <summary>A merge of two records moved the expense to the survivor.</summary>
    public void MoveToProvider(long partyId) => ProviderId = partyId;
}

/// <summary>Income other than charges (<c>Treasury.OtherIncome</c>, R-0012 FR-3), such as rent of the roof or bank
/// interest. Like an expense it never changes.</summary>
public sealed class OtherIncome : TrackedEntity, ITenantOwned, ITreasuryRecord
{
    private OtherIncome()
    {
        Description = "";
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public DateOnly Date { get; private set; }

    /// <summary>Its category: an income account the system does not post to itself.</summary>
    public long AccountId { get; private set; }

    public FundCode Fund { get; private set; }

    public long? BlockId { get; private set; }

    public Money Amount { get; private set; }

    public string Description { get; private set; }

    /// <summary>Where the money came in.</summary>
    public MoneyAccountKind ReceivedIn { get; private set; }

    /// <summary>Its entry; null only while the record is being saved, because the entry names the record.</summary>
    public long? JournalEntryId { get; private set; }

    public static Result<OtherIncome> Create(
        DateOnly date, DateOnly today, long accountId, FundCode fund, long? blockId, long rials, string? description, MoneyAccountKind receivedIn)
    {
        var errors = new List<DomainError>();
        TreasuryRules.CheckDayAndAmount(date, today, rials, errors);
        if (!Enum.IsDefined(fund))
        {
            errors.Add(new DomainError(TextRules.InvalidFormat, "fund"));
        }

        if (!Enum.IsDefined(receivedIn))
        {
            errors.Add(new DomainError(TextRules.InvalidFormat, "receivedIn"));
        }

        var text = TextRules.RequiredText(description, JournalEntry.DescriptionMaxLength, "description", errors);
        return errors.Count > 0
            ? Result.Failure<OtherIncome>(errors)
            : new OtherIncome
            {
                Date = date,
                AccountId = accountId,
                Fund = fund,
                BlockId = blockId,
                Amount = Money.FromRials(rials),
                Description = text,
                ReceivedIn = receivedIn,
            };
    }

    public JournalEntryDraft Draft(string incomeAccount) => new(
        Date,
        JournalEntryKind.OtherIncome,
        Description,
        [
            JournalLineDraft.Debit(ReceivedIn.LedgerAccount(), Fund, Amount, blockId: BlockId),
            JournalLineDraft.Credit(incomeAccount, Fund, Amount, blockId: BlockId),
        ]);

    public void PostedAs(long journalEntryId) => JournalEntryId = journalEntryId;
}

/// <summary>A move of the building's money between its accounts or funds (<c>Treasury.Transfer</c>). The lines of its
/// entry say how much moved in each fund.</summary>
public sealed class Transfer : TrackedEntity, ITenantOwned, ITreasuryRecord
{
    private Transfer()
    {
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public TransferKind Kind { get; private set; }

    public DateOnly Date { get; private set; }

    /// <summary>All funds together; for a replaced account, what it had, which may be zero in sum.</summary>
    public Money Amount { get; private set; }

    /// <summary>The decision behind a move between funds, set exactly for those.</summary>
    public long? DecisionId { get; private set; }

    /// <summary>Its entry; null only while the record is being saved, because the entry names the record.</summary>
    public long? JournalEntryId { get; private set; }

    public static Transfer Record(TransferKind kind, DateOnly date, Money amount, long? decisionId) => new()
    {
        Kind = kind,
        Date = date,
        Amount = amount,
        DecisionId = decisionId,
    };

    public void PostedAs(long journalEntryId) => JournalEntryId = journalEntryId;
}

/// <summary>What the building paid back to a manager (<c>Treasury.ManagerReimbursement</c>, R-0012 FR-2). The lines of
/// its entry say how much came from each fund.</summary>
public sealed class ManagerReimbursement : TrackedEntity, ITenantOwned, ITreasuryRecord
{
    private ManagerReimbursement()
    {
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public long ManagementTermId { get; private set; }

    public DateOnly Date { get; private set; }

    public Money Amount { get; private set; }

    public MoneyAccountKind PaidFrom { get; private set; }

    /// <summary>The manager's payment detail as it was, or null when paid in cash.</summary>
    public long? PaidToId { get; private set; }

    /// <summary>Its entry; null only while the record is being saved, because the entry names the record.</summary>
    public long? JournalEntryId { get; private set; }

    public static ManagerReimbursement Record(long managementTermId, DateOnly date, Money amount, MoneyAccountKind paidFrom, long? paidToId) => new()
    {
        ManagementTermId = managementTermId,
        Date = date,
        Amount = amount,
        PaidFrom = paidFrom,
        PaidToId = paidToId,
    };

    public void PostedAs(long journalEntryId) => JournalEntryId = journalEntryId;
}

/// <summary>A payment detail as it was when money was paid to it (<c>Treasury.PaidTo</c>, R-0027 FR-5, AC-5): a copy, so
/// later changes of the detail do not change past payments.</summary>
public sealed class PaidTo : TrackedEntity, ITenantOwned, IHoldsBankNumber
{
    private PaidTo()
    {
        LookupKey = "";
        Value = "";
        Last4 = "";
        HolderName = "";
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public BankNumberKind Kind { get; private set; }

    public string LookupKey { get; private set; }

    public string Value { get; private set; }

    public bool IsEncrypted { get; private set; }

    public string Last4 { get; private set; }

    public string? BankName { get; private set; }

    public string HolderName { get; private set; }

    public static PaidTo CopyOf(PaymentDetail detail)
    {
        ArgumentNullException.ThrowIfNull(detail);
        return new PaidTo
        {
            Kind = detail.Kind,
            LookupKey = detail.LookupKey,
            Value = detail.Value,
            IsEncrypted = detail.IsEncrypted,
            Last4 = detail.Last4,
            BankName = detail.BankName,
            HolderName = detail.HolderName,
        };
    }
}

/// <summary>A file of an expense: an invoice or a receipt. Files are added and never removed (R-0017 FR-5).</summary>
public sealed class ExpenseFile : TrackedEntity, ITenantOwned
{
    public const int MaxPerExpense = 10;

    private ExpenseFile()
    {
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public long ExpenseId { get; private set; }

    public long FileId { get; private set; }

    public static ExpenseFile Of(long expenseId, long fileId) => new() { ExpenseId = expenseId, FileId = fileId };
}

/// <summary>A file of another income, like <see cref="ExpenseFile"/>.</summary>
public sealed class OtherIncomeFile : TrackedEntity, ITenantOwned
{
    public const int MaxPerIncome = 10;

    private OtherIncomeFile()
    {
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public long OtherIncomeId { get; private set; }

    public long FileId { get; private set; }

    public static OtherIncomeFile Of(long otherIncomeId, long fileId) => new() { OtherIncomeId = otherIncomeId, FileId = fileId };
}

public static class MoneyAccountKinds
{
    /// <summary>The account of the chart that holds the money of this kind.</summary>
    public static string LedgerAccount(this MoneyAccountKind kind) => kind == MoneyAccountKind.Bank ? ChartOfAccounts.Bank : ChartOfAccounts.CashBox;
}
