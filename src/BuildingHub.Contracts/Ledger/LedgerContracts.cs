using System.Text.Json.Serialization;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.People;

namespace BuildingHub.Contracts.Ledger;

/// <summary>The group an account belongs to.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<AccountType>))]
public enum AccountType
{
    Asset,
    Liability,
    FundBalance,
    Income,
    OperationalExpense,
    CapitalExpense,
    ExceptionalExpense,
}

[JsonConverter(typeof(JsonStringEnumConverter<FundCode>))]
public enum FundCode
{
    Owner,
    ResidentOperating,
    Reserve,
    ShortfallCoverage,
}

[JsonConverter(typeof(JsonStringEnumConverter<JournalEntryKind>))]
public enum JournalEntryKind
{
    Charge,
    Payment,
    Expense,
    CashDeposit,
    Adjusting,
    Reversal,
    YearClose,
    OtherIncome,
    Reimbursement,
    FundTransfer,
    AccountTransfer,
    Opening,
}

[JsonConverter(typeof(JsonStringEnumConverter<FiscalYearStatus>))]
public enum FiscalYearStatus
{
    /// <summary>Not started: it follows from a planned change of the fiscal-year start.</summary>
    Planned,
    Open,
    Closed,
}

/// <summary>An account of the chart. <c>Balance</c> is in rials on the account's normal side (credits for liabilities,
/// fund balances and income), all funds together; null for a past manager, who sees only their term's entries.</summary>
public sealed record AccountItem(long Id, string Code, string NameFa, string NameEn, AccountType Type, bool IsSystem, bool IsActive, long? Balance);

/// <summary>The chart of accounts by code, inactive accounts included. Balances are as of <c>AsOf</c>; income and
/// expenses count from the start of the fiscal year, before its closing entries.</summary>
public sealed record AccountsResponse(DateOnly YearStart, DateOnly YearEnd, DateOnly AsOf, IReadOnlyList<AccountItem> Items);

/// <summary>A new account: four digits starting with the group's digit (1 assets, 2 liabilities, 4 income, 5
/// operational, 6 capital and exceptional expenses). Fund balance accounts cannot be added.</summary>
public sealed record AddAccountRequest(AccountType Type, string Code, string NameFa, string NameEn);

public sealed record RenameAccountRequest(string NameFa, string NameEn);

/// <summary>A fiscal year or gap-filler period. <c>Label</c> is its Solar Hijri year, or two joined with a hyphen.
/// <c>Id</c> is null while nothing has been posted to a period that follows from the calendar only. <c>IsInitial</c> marks the
/// first period, from the start day of the books on (R-0032 FR-2); it may be shorter than a year.</summary>
public sealed record FiscalYearItem(
    long? Id,
    string Label,
    DateOnly StartDate,
    DateOnly EndDate,
    FiscalYearStatus Status,
    bool IsGap,
    bool IsCurrent,
    int EntryCount,
    DateTimeOffset? ClosedAt,
    bool CanClose,
    bool CanReopen,
    bool IsInitial = false);

/// <summary>The Solar Hijri month and day fiscal years start on.</summary>
public sealed record FiscalYearStart(int Month, int Day);

/// <summary>A change of the start that has not begun: the gap-filler period starts on <c>GapStart</c>, the first year
/// with the new start on <c>FirstYearStart</c>. It can be cancelled before <c>GapStart</c>.</summary>
public sealed record PlannedFiscalYearStart(int Month, int Day, DateOnly GapStart, DateOnly FirstYearStart);

/// <summary>The building's fiscal years, newest first.</summary>
public sealed record FiscalYearsResponse(IReadOnlyList<FiscalYearItem> Items, FiscalYearStart Start, PlannedFiscalYearStart? PlannedStart);

/// <summary>The start day of later fiscal years: month 1 to 12, day 1 to 29.</summary>
public sealed record ChangeFiscalYearStartRequest(int Month, int Day);

public sealed record CloseFiscalYearRequest(string? TotpCode, long? ApprovalId = null);

public sealed record ReopenFiscalYearRequest(string Reason, string? TotpCode, long? ApprovalId = null);

/// <summary>A closed or reopened year, with the numbers of the closing entries or their reversals, one per fund that
/// had income or expenses.</summary>
public sealed record FiscalYearClosingResponse(long Id, string Label, FiscalYearStatus Status, IReadOnlyList<long> EntryNumbers);

/// <summary>A line of an adjusting entry, in rials: either <c>Debit</c> or <c>Credit</c> is above zero.
/// <c>BlockId</c> is null for the whole building.</summary>
public sealed record AdjustingLine(string AccountCode, FundCode Fund, long Debit, long Credit, long? BlockId = null);

public sealed record PostAdjustingEntryRequest(DateOnly Date, string Reason, IReadOnlyList<AdjustingLine> Lines);

/// <summary><c>Date</c> is the reversal's own date, on or after the entry's.</summary>
public sealed record ReverseEntryRequest(DateOnly Date, string Reason);

/// <summary>An entry named by another one.</summary>
public sealed record JournalEntryReference(long Id, long Number, DateOnly Date, string Description);

/// <summary>An entry in the journal. <c>Amount</c> is its total debit. <c>Description</c> is the reason for adjusting
/// entries and reversals, the year's label for a year close, and may be empty for moves of money, reimbursements and opening
/// balances.</summary>
public sealed record JournalEntryItem(
    long Id,
    long FiscalYearId,
    long Number,
    DateOnly Date,
    JournalEntryKind Kind,
    string Description,
    long Amount,
    JournalEntryReference? Reverses,
    bool IsReversed);

/// <summary>The apartment whose owner or resident a line is about.</summary>
public sealed record JournalLineApartment(long Id, string Label, TenureKind TenureKind);

/// <summary>A line of an entry. <c>Block</c> is null for the whole building; <c>MoneyAccount</c> is set on lines of the bank
/// and the cash box (R-0029 FR-5), <c>Apartment</c> on lines of a tenure.</summary>
public sealed record JournalLineItem(
    string AccountCode, string NameFa, string NameEn, FundCode Fund, long Debit, long Credit, long? TenureId, BlockReference? Block = null,
    Treasury.MoneyAccountReference? MoneyAccount = null, JournalLineApartment? Apartment = null);

/// <summary>An entry with its lines. <c>PostedBy</c> is null when the system posted it. <c>CanReverse</c> is true for an
/// adjusting entry that was not reversed.</summary>
public sealed record JournalEntryDetails(
    long Id,
    long FiscalYearId,
    string FiscalYearLabel,
    long Number,
    DateOnly Date,
    JournalEntryKind Kind,
    string Description,
    string? SourceType,
    long? SourceId,
    string? PostedBy,
    DateTimeOffset PostedAt,
    JournalEntryReference? Reverses,
    JournalEntryReference? ReversedBy,
    bool CanReverse,
    IReadOnlyList<JournalLineItem> Lines);

public sealed record TrialBalanceItem(string AccountCode, string NameFa, string NameEn, AccountType Type, FundCode Fund, long Debit, long Credit);

/// <summary>The debits and credits of a period, per account and fund, in rials. They are equal within each fund.</summary>
public sealed record TrialBalanceResponse(DateOnly From, DateOnly To, IReadOnlyList<TrialBalanceItem> Items);
