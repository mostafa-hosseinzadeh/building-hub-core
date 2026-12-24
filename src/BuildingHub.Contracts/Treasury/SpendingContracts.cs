using System.Text.Json.Serialization;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Charges;
using BuildingHub.Contracts.Files;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Contracts.People;

namespace BuildingHub.Contracts.Treasury;

/// <summary>What an expense was paid from.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PaidFrom>))]
public enum PaidFrom
{
    Bank,
    CashBox,

    /// <summary>The manager's own pocket; the building owes it to them (R-0012 FR-2).</summary>
    Manager,
}

[JsonConverter(typeof(JsonStringEnumConverter<ExpenseWarningKind>))]
public enum ExpenseWarningKind
{
    /// <summary>The expense has no file (R-0012 FR-5), unless the building turned the warning off.</summary>
    NoAttachment,

    /// <summary>The block spent more of the fund than was charged to it (R-0028 FR-7).</summary>
    BlockShort,

    /// <summary>The fund has less money than it owes to managers.</summary>
    FundShort,
}

/// <summary>A payment detail as it was on the day of a payment (R-0027 FR-5). <c>Number</c> is for the active manager and the
/// auditor; everyone else gets <c>Last4</c>.</summary>
public sealed record PaidToItem(BankNumberKind Kind, string? Number, string Last4, string? BankName, string HolderName);

/// <summary>A cost category named by an expense.</summary>
public sealed record CostCategoryReference(long Id, string NameFa, string NameEn);

/// <summary>An expense in the list. <c>Kind</c> is the type of the category's expense account: operational, capital or
/// exceptional. <c>Payee</c> is the provider's name or the one-off payee; <c>ProviderId</c> is null for the latter.</summary>
public sealed record ExpenseItem(
    long Id,
    DateOnly Date,
    CostCategoryReference Category,
    AccountType Kind,
    FundCode Fund,
    BlockReference? Block,
    long Amount,
    string Description,
    PaidFrom PaidFrom,
    long? ProviderId,
    string Payee,
    PaidToItem? PaidTo,
    int FileCount,
    long JournalEntryId,
    bool IsReversed);

/// <summary>A page of expenses. <c>TotalAmount</c> is of all expenses that match, without the reversed ones.</summary>
public sealed record ExpenseList(IReadOnlyList<ExpenseItem> Items, int Page, int PageSize, int Total, long TotalAmount);

/// <summary>An expense with its files. <c>PaidBy</c> is the manager who paid it themselves.</summary>
public sealed record ExpenseDetails(ExpenseItem Expense, string? PaidBy, IReadOnlyList<FileItem> Files, RecordReversal? Reversal);

/// <summary>
/// An expense (R-0012 FR-1). The payee is a <c>ProviderId</c> or a <c>PayeeName</c>. <c>PaymentDetailId</c> is the provider's
/// detail that was used; without it the provider's default is, unless the expense was paid in cash. <c>BlockId</c> is null
/// for the whole building.
/// </summary>
public sealed record RecordExpenseRequest(
    DateOnly Date,
    long CategoryId,
    FundCode Fund,
    long Amount,
    string? Description,
    PaidFrom PaidFrom,
    long? BlockId = null,
    long? ProviderId = null,
    long? PaymentDetailId = null,
    string? PayeeName = null,
    IReadOnlyList<long>? FileIds = null);

/// <summary>Something to know about a recorded expense; it is recorded all the same. <c>Amount</c> is the shortage in rials,
/// null for a missing attachment.</summary>
public sealed record ExpenseWarning(ExpenseWarningKind Kind, long? Amount);

public sealed record RecordExpenseResponse(ExpenseDetails Expense, IReadOnlyList<ExpenseWarning> Warnings);

/// <summary>Adds uploaded files to a record; none is ever removed.</summary>
public sealed record AddRecordFilesRequest(IReadOnlyList<long>? FileIds);

/// <summary>Income other than charges (R-0012 FR-3). <c>Category</c> is an income account.</summary>
public sealed record OtherIncomeItem(
    long Id,
    DateOnly Date,
    AccountReference Category,
    FundCode Fund,
    BlockReference? Block,
    long Amount,
    string Description,
    MoneyAccountKind ReceivedIn,
    IReadOnlyList<FileItem> Files,
    long JournalEntryId,
    RecordReversal? Reversal);

/// <summary>Records other income on an active income account that the system does not post to itself.</summary>
public sealed record RecordOtherIncomeRequest(
    DateOnly Date,
    long AccountId,
    FundCode Fund,
    long Amount,
    string? Description,
    MoneyAccountKind ReceivedIn,
    long? BlockId = null,
    IReadOnlyList<long>? FileIds = null);

/// <summary>A line of a manager's account: what they paid for the building, or what was paid back to them, and what the
/// building owed them after it, all funds together. <c>ReimbursementId</c> is set on reimbursements.</summary>
public sealed record ManagerAccountLine(
    long JournalEntryId,
    DateOnly Date,
    JournalEntryKind Kind,
    string Description,
    FundCode Fund,
    long Paid,
    long Reimbursed,
    long OwedAfter,
    long? ReimbursementId,
    bool IsReversed);

/// <summary>What the building owes a manager of one term (R-0012 FR-2), and how it came to that, the oldest first.
/// <c>HasPaymentDetails</c> is false until the manager recorded their own; until then nothing is recorded here (R-0027
/// FR-6).</summary>
public sealed record ManagerAccount(
    long ManagementTermId,
    string? ManagerName,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    bool IsOwn,
    bool HasPaymentDetails,
    long Owed,
    IReadOnlyList<FundAmount> OwedByFund,
    IReadOnlyList<ManagerAccountLine> Lines);

/// <summary>Pays a manager back, from the funds that owe them. <c>ManagementTermId</c> is the signed-in manager's own term
/// when null; <c>PaymentDetailId</c> their default detail. Nothing is copied when it was paid in cash.</summary>
public sealed record ReimburseManagerRequest(
    DateOnly Date,
    IReadOnlyList<FundAmount>? Amounts,
    MoneyAccountKind PaidFrom,
    long? ManagementTermId = null,
    long? PaymentDetailId = null,
    string? Note = null);

/// <summary>A reimbursement of a manager.</summary>
public sealed record ReimbursementDetails(
    long Id,
    long ManagementTermId,
    string? ManagerName,
    DateOnly Date,
    long Amount,
    IReadOnlyList<FundAmount> Amounts,
    MoneyAccountKind PaidFrom,
    PaidToItem? PaidTo,
    string Description,
    long JournalEntryId,
    RecordReversal? Reversal);
