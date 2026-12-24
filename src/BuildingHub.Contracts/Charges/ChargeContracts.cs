using System.Text.Json.Serialization;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Contracts.People;
using BuildingHub.Contracts.Rules;
using BuildingHub.Contracts.Treasury;

namespace BuildingHub.Contracts.Charges;

[JsonConverter(typeof(JsonStringEnumConverter<ChargeBatchState>))]
public enum ChargeBatchState
{
    Draft,
    Issued,
    Reversed,
}

/// <summary>Why an apartment has no share of a line.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<NoShareReason>))]
public enum NoShareReason
{
    Exempt,
    Vacant,
    NoResidents,
    NotListed,
}

/// <summary>An amount of a manual list, in rials.</summary>
public sealed record ApartmentAmount(long ApartmentId, long Amount);

/// <summary>
/// A line to save (R-0008 FR-1 to FR-5): it follows the rule <c>RuleId</c> or has <c>Settings</c> of its own, never both.
/// <c>Amount</c> is the total, or the amount of each apartment for <c>Fixed</c>; a manual list has <c>ApartmentAmounts</c>
/// instead. <c>BlockId</c> is null for the whole building. <c>ExpenseId</c> is the expense the line recovers; a recurring
/// charge takes none.
/// </summary>
public sealed record SaveChargeLine(
    long CategoryId,
    long? Amount = null,
    long? RuleId = null,
    RuleSettings? Settings = null,
    long? BlockId = null,
    long? ExpenseId = null,
    IReadOnlyList<long>? ExemptApartmentIds = null,
    IReadOnlyList<ApartmentAmount>? ApartmentAmounts = null,
    string? Note = null);

/// <summary>A draft with all of its lines, which replace the ones it had. <c>From</c> and <c>To</c> are the first and the last
/// day of the period, a year at most.</summary>
public sealed record SaveChargeRequest(string? Name, DateOnly From, DateOnly To, IReadOnlyList<SaveChargeLine>? Lines);

/// <summary>The rule a line follows. The version is null until it is known: the one in force on the last day of the
/// period.</summary>
public sealed record ChargeRuleReference(long RuleId, string NameFa, string? NameEn, long? VersionId, int? VersionNumber);

/// <summary>A line of a charge or a recurring charge. <c>Settings</c> are null while it follows a rule and is not issued: the
/// preview has them.</summary>
public sealed record ChargeLineItem(
    long Id,
    CostCategoryReference Category,
    PayerRole Payer,
    FundCode Fund,
    BlockReference? Block,
    long? Amount,
    ChargeRuleReference? Rule,
    RuleSettings? Settings,
    long? ExpenseId,
    IReadOnlyList<long> ExemptApartmentIds,
    IReadOnlyList<ApartmentAmount> ApartmentAmounts,
    string? Note);

/// <summary>Days a share was worked out from. <c>Value</c> is the area, the residents or the ratio on each of them, and 1
/// where the method uses none.</summary>
public sealed record ShareDays(DateOnly From, DateOnly To, decimal Value, bool IsVacant);

/// <summary>What one tenure owes of a line, and why (FR-8): <c>Weight</c> of the line's <c>TotalWeight</c> is its part.
/// <c>Payers</c> are the known resident, or the owners by share; empty when nobody is named. <c>Rounding</c> is what
/// rounding up added, <c>Buffer</c> a debt of its own to the shortfall reserve (FR-7).</summary>
public sealed record ChargeShare(
    long ApartmentId,
    string Apartment,
    long TenureId,
    TenureKind TenureKind,
    IReadOnlyList<string> Payers,
    decimal Weight,
    IReadOnlyList<ShareDays> Days,
    long Share,
    long Rounding,
    long Buffer);

public sealed record ApartmentWithoutShare(long ApartmentId, string Apartment, NoShareReason Reason);

/// <summary>A line split among tenures by <c>Settings</c>, with the rule version it follows. <c>Line</c> is its place among the
/// lines, from 0. <c>WithoutShare</c> is known in a preview only.</summary>
public sealed record ChargeLineShares(
    int Line,
    RuleSettings Settings,
    ChargeRuleReference? Rule,
    decimal TotalWeight,
    long Share,
    long Rounding,
    long Buffer,
    IReadOnlyList<ChargeShare> Shares,
    IReadOnlyList<ApartmentWithoutShare> WithoutShare);

/// <summary>Why a charge cannot be issued: an error code, with the line, apartment and days it is about, if any.</summary>
public sealed record ChargeProblem(string Code, int? Line, long? ApartmentId, string? Apartment, DateOnly? From, DateOnly? To);

/// <summary>What a charge comes to: everything owed, the number of tenures that owe it, and the amounts by fund.</summary>
public sealed record ChargeTotals(long Total, int PayerCount, IReadOnlyList<FundAmount> Funds);

/// <summary>What issuing would charge now (FR-8). <c>Fingerprint</c> identifies exactly these shares: issuing takes it back
/// and is refused when they changed since. With <c>Problems</c> it is null, and the lines with a problem are left
/// out.</summary>
public sealed record ChargePreview(string? Fingerprint, ChargeTotals Totals, IReadOnlyList<ChargeLineShares> Lines, IReadOnlyList<ChargeProblem> Problems);

/// <summary>A charge in the list. <c>WholeBuilding</c> and <c>Blocks</c> say whom its lines are for; <c>Total</c> is null for a
/// draft.</summary>
public sealed record ChargeItem(
    long Id,
    string Name,
    DateOnly From,
    DateOnly To,
    ChargeBatchState State,
    bool WholeBuilding,
    IReadOnlyList<BlockReference> Blocks,
    DateOnly? IssueDate,
    DateOnly? DueDate,
    long? Total,
    long? RecurringChargeId);

/// <summary>What was issued, as it was on that day.</summary>
public sealed record IssuedCharge(long JournalEntryId, string? IssuedBy, ChargeTotals Totals, IReadOnlyList<ChargeLineShares> Lines, RecordReversal? Reversal);

/// <summary>A charge with its lines, and once issued with every share.</summary>
public sealed record ChargeDetails(ChargeItem Charge, IReadOnlyList<ChargeLineItem> Lines, IssuedCharge? Issued);

/// <summary>Issues a draft as it was previewed. Without a <c>DueDate</c> it is due the building's number of days after
/// <c>IssueDate</c>.</summary>
public sealed record IssueChargeRequest(string? Fingerprint, DateOnly IssueDate, DateOnly? DueDate = null);

public sealed record SaveRecurringChargeRequest(string? Name, IReadOnlyList<SaveChargeLine>? Lines);

/// <summary>A charge made from a recurring one.</summary>
public sealed record RecurringChargePeriod(long ChargeId, DateOnly From, DateOnly To);

/// <summary>A recurring charge (FR-10). <c>NextFrom</c> and <c>NextTo</c> are the Solar Hijri month after its latest charge or
/// draft, or this month.</summary>
public sealed record RecurringChargeItem(
    long Id,
    string Name,
    bool IsActive,
    IReadOnlyList<ChargeLineItem> Lines,
    RecurringChargePeriod? LastIssued,
    IReadOnlyList<RecurringChargePeriod> Drafts,
    DateOnly NextFrom,
    DateOnly NextTo);

/// <summary>Makes a draft for a period, to add lines. Without a <c>Name</c> it is named after the recurring charge.</summary>
public sealed record DraftRecurringChargeRequest(DateOnly From, DateOnly To, string? Name = null);

/// <summary>Issues a period of a recurring charge at once, as it was previewed.</summary>
public sealed record IssueRecurringChargeRequest(DateOnly From, DateOnly To, string? Fingerprint, DateOnly IssueDate, DateOnly? DueDate = null, string? Name = null);
