using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.Ledger;

/// <summary>What an entry records; the journal filters by it.</summary>
public enum JournalEntryKind
{
    Charge,
    Payment,
    Expense,
    CashDeposit,

    /// <summary>A manual entry of the manager, with a reason (R-0007 FR-9).</summary>
    Adjusting,

    /// <summary>Takes back an earlier entry (R-0007 FR-3).</summary>
    Reversal,

    /// <summary>Moves a fund's income and expenses of a year to its balance (R-0007 FR-7).</summary>
    YearClose,

    /// <summary>Income other than charges, such as rent of the roof (R-0012 FR-3).</summary>
    OtherIncome,

    /// <summary>Pays a manager back what they paid for the building (R-0012 FR-2).</summary>
    Reimbursement,

    /// <summary>Moves money between funds, with a decision (R-0007 FR-8).</summary>
    FundTransfer,

    /// <summary>Moves the money of a replaced bank account to the new one (R-0012 FR-4).</summary>
    AccountTransfer,

    /// <summary>What a fund had and owed on the start day of the books (R-0032 FR-5).</summary>
    Opening,
}

/// <summary>A posted journal entry (<c>Ledger.JournalEntry</c>, R-0007 FR-3, FR-4). It never changes and is never
/// deleted, which the database enforces; a correction is a reversing entry.</summary>
public sealed class JournalEntry : ITenantOwned
{
    public const int DescriptionMaxLength = 500;
    public const int SourceTypeMaxLength = 60;

    private readonly List<JournalLine> _lines = [];

    private JournalEntry()
    {
        Description = "";
    }

    public long Id { get; private set; }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public long FiscalYearId { get; private set; }

    /// <summary>1, 2, 3 and so on within the fiscal year, without gaps.</summary>
    public long Number { get; private set; }

    public DateOnly EntryDate { get; private set; }

    public JournalEntryKind Kind { get; private set; }

    public string Description { get; private set; }

    public string? SourceType { get; private set; }

    public long? SourceId { get; private set; }

    public long? ReversesEntryId { get; private set; }

    public DateTimeOffset PostedAt { get; private set; }

    /// <summary>Null when the system posted the entry by itself.</summary>
    public long? PostedByUserId { get; private set; }

    /// <summary>The management term open when the entry was posted; past managers read the entries of their term.</summary>
    public long? ManagementTermId { get; private set; }

    public IReadOnlyList<JournalLine> Lines => _lines;

    /// <summary>The entry of a valid <paramref name="draft"/>. Only <c>LedgerPostingService</c> calls this, with the
    /// year of the date, the next number, the accounts and funds the draft names, and the open money account of each
    /// ledger account that holds money (<see cref="ChartOfAccounts.HoldsMoney"/>).</summary>
    public static JournalEntry Post(
        JournalEntryDraft draft,
        long fiscalYearId,
        long number,
        IReadOnlyDictionary<string, long> accountIds,
        IReadOnlyDictionary<FundCode, long> fundIds,
        IReadOnlyDictionary<string, long> moneyAccountIds,
        DateTimeOffset postedAt,
        long? postedByUserId,
        long? managementTermId)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(accountIds);
        ArgumentNullException.ThrowIfNull(fundIds);
        ArgumentNullException.ThrowIfNull(moneyAccountIds);
        if (draft.Validate().Count > 0)
        {
            throw new InvalidOperationException("Only a valid entry is posted.");
        }

        var entry = new JournalEntry
        {
            FiscalYearId = fiscalYearId,
            Number = number,
            EntryDate = draft.Date,
            Kind = draft.Kind,
            Description = PersianText.Clean(draft.Description) ?? "",
            SourceType = draft.Source?.Type,
            SourceId = draft.Source?.Id,
            ReversesEntryId = draft.ReversesEntryId,
            PostedAt = postedAt,
            PostedByUserId = postedByUserId,
            ManagementTermId = managementTermId,
        };
        entry._lines.AddRange(draft.Lines.Select(l => JournalLine.Create(
            l,
            accountIds[l.AccountCode],
            fundIds[l.Fund],
            ChartOfAccounts.HoldsMoney(l.AccountCode) ? l.MoneyAccountId ?? moneyAccountIds[l.AccountCode] : null)));
        return entry;
    }
}

/// <summary>A line of a posted entry (<c>Ledger.JournalLine</c>): either a debit or a credit.</summary>
public sealed class JournalLine : ITenantOwned
{
    private JournalLine()
    {
    }

    /// <summary>The largest amount of one line, 10^15 rials: far above any building's, and small enough that the sums
    /// of the ledger never overflow.</summary>
    public static Money MaxAmount { get; } = Money.FromRials(1_000_000_000_000_000);

    public long Id { get; private set; }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public long JournalEntryId { get; private set; }

    public long AccountId { get; private set; }

    public long FundId { get; private set; }

    /// <summary>The debit in rials, 0 for a credit line. Stored as a plain number so the database can sum it; use
    /// <see cref="Debit"/> in code.</summary>
    public long DebitRials { get; private set; }

    /// <summary>The credit in rials, 0 for a debit line; see <see cref="DebitRials"/>.</summary>
    public long CreditRials { get; private set; }

    public Money Debit => Money.FromRials(DebitRials);

    public Money Credit => Money.FromRials(CreditRials);

    /// <summary>Whose receivable or advance the line changes.</summary>
    public long? TenureId { get; private set; }

    /// <summary>Which manager's payable the line changes.</summary>
    public long? ManagementTermId { get; private set; }

    /// <summary>The block the line belongs to, or null for the whole building (R-0028 FR-7, ADR 0023). Entries balance
    /// per fund, not per block.</summary>
    public long? BlockId { get; private set; }

    /// <summary>The bank account or cash box whose money the line changes; set exactly on lines of the bank and the
    /// cash box (R-0029 FR-5, ADR 0024).</summary>
    public long? MoneyAccountId { get; private set; }

    internal static JournalLine Create(JournalLineDraft draft, long accountId, long fundId, long? moneyAccountId) => new()
    {
        AccountId = accountId,
        FundId = fundId,
        DebitRials = draft.IsDebit ? draft.Amount.Rials : 0,
        CreditRials = draft.IsDebit ? 0 : draft.Amount.Rials,
        TenureId = draft.TenureId,
        ManagementTermId = draft.ManagementTermId,
        BlockId = draft.BlockId,
        MoneyAccountId = moneyAccountId,
    };
}
