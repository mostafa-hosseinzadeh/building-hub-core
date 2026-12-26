using System.Text.Json.Serialization;
using BuildingHub.Contracts.People;

namespace BuildingHub.Contracts.Ledger;

/// <summary>What a fund has on the start day (R-0032 FR-4), in rials, zero or more.</summary>
public sealed record OpeningFundMoney(FundCode Fund, long Bank, long CashBox);

/// <summary>What a tenure owes on the start day (R-0032 FR-3), at most one sum per fund. <c>Fund</c> is by default the owner
/// fund for an ownership and the resident operating fund for a residency. <c>OwedSince</c> is by default the start
/// day.</summary>
public sealed record OpeningDebt(long TenureId, long Amount, FundCode? Fund = null, DateOnly? OwedSince = null);

/// <summary>What a tenure paid in advance, with the same default fund as a debt.</summary>
public sealed record OpeningCredit(long TenureId, long Amount, FundCode? Fund = null);

/// <summary>What a fund owes a manager. <c>ManagementTermId</c> is by default the active manager's term.</summary>
public sealed record OpeningOwedToManager(FundCode Fund, long Amount, long? ManagementTermId = null);

/// <summary>All opening figures together. Saving them replaces the ones there are.</summary>
public sealed record OpeningFigures(
    IReadOnlyList<OpeningFundMoney>? Money,
    IReadOnlyList<OpeningDebt>? Debts,
    IReadOnlyList<OpeningCredit>? Credits,
    IReadOnlyList<OpeningOwedToManager>? OwedToManagers);

/// <summary><c>Fingerprint</c> is the one of the balance sheet the manager saw.</summary>
public sealed record ConfirmOpeningBalancesRequest(string Fingerprint, string? TotpCode, long? ApprovalId = null);

/// <summary>Corrected figures (R-0032 FR-9): all of them, the ones that stay included. <c>Fingerprint</c> is the one the
/// correction started from. <c>BankBuildingBalance</c> corrects the building's part of the bank account's opening balance
/// too, which the funds' bank money must equal; null leaves it.</summary>
public sealed record CorrectOpeningBalancesRequest(
    OpeningFigures Figures, string Reason, string Fingerprint, string? TotpCode, long? BankBuildingBalance = null, long? ApprovalId = null);

[JsonConverter(typeof(JsonStringEnumConverter<OpeningBalancesStatus>))]
public enum OpeningBalancesStatus
{
    /// <summary>The books have not started, and nothing can be posted.</summary>
    Draft,

    /// <summary>The books started, and the initial period is open: figures can be corrected.</summary>
    Confirmed,

    /// <summary>The initial period is closed.</summary>
    Closed,
}

/// <summary>A fund in the opening balance sheet (R-0032 FR-5), in rials. <c>Balance</c> is the money and the debts, less the
/// credits and what is owed to managers. <c>JournalEntryId</c> is its opening entry in force, null for a draft.</summary>
public sealed record OpeningFundItem(
    FundCode Fund, long Bank, long CashBox, long Debts, long Credits, long OwedToManagers, long Balance, long? JournalEntryId);

/// <summary>An opening debt or credit. <c>Payers</c> are the owners, or the contact of a residency, as far as they are
/// recorded. <c>OwedSince</c> is set on debts only, and <c>Paid</c> is what was paid of one.</summary>
public sealed record OpeningTenureItem(
    long TenureId, string Apartment, TenureKind TenureKind, IReadOnlyList<string> Payers, FundCode Fund, long Amount, DateOnly? OwedSince, long Paid);

/// <summary>What a fund owes a manager.</summary>
public sealed record OpeningManagerItem(long ManagementTermId, string? Manager, FundCode Fund, long Amount);

/// <summary>The opening balances: the initial period from <c>StartDate</c> to <c>PeriodEnd</c>, the balance sheet by fund and
/// the figures behind it. <c>BankBuildingBalance</c> is the building's part of the bank account's opening balance, null
/// without an account; <c>BankDifference</c> is that part less what the funds have in the bank, and has to be zero.</summary>
public sealed record OpeningBalancesResponse(
    OpeningBalancesStatus Status,
    DateOnly StartDate,
    DateOnly PeriodEnd,
    DateTimeOffset? ConfirmedAt,
    string? ConfirmedBy,
    string Fingerprint,
    long? BankBuildingBalance,
    long BankDifference,
    IReadOnlyList<OpeningFundItem> Funds,
    IReadOnlyList<OpeningTenureItem> Debts,
    IReadOnlyList<OpeningTenureItem> Credits,
    IReadOnlyList<OpeningManagerItem> OwedToManagers);

[JsonConverter(typeof(JsonStringEnumConverter<OwnOpeningKind>))]
public enum OwnOpeningKind
{
    /// <summary>What the tenure owed on the start day; paid like any other debt.</summary>
    Debt,

    /// <summary>What the tenure had paid in advance.</summary>
    Credit,
}

/// <summary>The last correction of an opening figure (R-0032 FR-9): its day and the amount before, 0 when the figure was
/// added. The reason is the manager's and is not given.</summary>
public sealed record OpeningCorrection(DateOnly Date, long Before);

/// <summary>An opening debt or credit of one of the user's own tenures (R-0032 FR-8). <c>OwedSince</c> is set on debts,
/// <c>Paid</c> is what was paid of one, and an <c>Amount</c> of 0 is a figure that a correction took back.</summary>
public sealed record OwnOpeningItem(
    long TenureId, long ApartmentId, OwnOpeningKind Kind, FundCode Fund, long Amount, long Paid, DateOnly? OwedSince, OpeningCorrection? Correction);

/// <summary>The user's own part of the opening balances, empty until the books started on <c>StartDate</c>.</summary>
public sealed record OwnOpeningBalances(DateOnly StartDate, IReadOnlyList<OwnOpeningItem> Items);
