using System.Text.Json.Serialization;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Contracts.People;

namespace BuildingHub.Contracts.Treasury;

/// <summary>Where the building keeps money.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<MoneyAccountKind>))]
public enum MoneyAccountKind
{
    Bank,
    CashBox,
}

[JsonConverter(typeof(JsonStringEnumConverter<TransferKind>))]
public enum TransferKind
{
    /// <summary>From the cash box into the bank (R-0011 FR-6).</summary>
    CashDeposit,

    /// <summary>From one fund to another, with a decision (R-0007 FR-8).</summary>
    BetweenFunds,

    /// <summary>From a replaced bank account to the new one (R-0012 FR-4).</summary>
    AccountReplacement,
}

[JsonConverter(typeof(JsonStringEnumConverter<BankAccountAction>))]
public enum BankAccountAction
{
    Added,
    Changed,
    Replaced,
}

/// <summary>A bank of the installation's list (R-0029 FR-2). <c>MaxReserve</c> is the largest reserve of an account, in
/// rials.</summary>
public sealed record BankItem(long Id, string NameFa, string NameEn, long MaxReserve);

/// <summary>A bank account or the cash box, named by a journal line. The bank and <c>Last4</c> of the account number are
/// null for the cash box.</summary>
public sealed record MoneyAccountReference(long Id, MoneyAccountKind Kind, string? BankNameFa, string? BankNameEn, string? Last4);

/// <summary>A number of the bank account. <c>Number</c> is for the active manager and the auditor; everyone else gets
/// <c>Last4</c>.</summary>
public sealed record BankAccountNumber(string? Number, string Last4);

/// <summary>A bank account of the building (R-0029 FR-1). <c>ActiveTo</c> is null for the one in use. <c>Balance</c> is what the
/// ledger says it holds now. The opening amounts are of <c>ActiveFrom</c> (FR-6): <c>OpeningPersonalBalance</c> is the bank
/// balance less the reserve and the building's part.</summary>
public sealed record BankAccountItem(
    long Id,
    BankItem Bank,
    BankAccountNumber AccountNumber,
    BankAccountNumber? Iban,
    BankAccountNumber? CardNumber,
    string? BranchName,
    string? BranchCode,
    IReadOnlyList<string> HolderNames,
    long Reserve,
    long OpeningBankBalance,
    long OpeningBuildingBalance,
    long OpeningPersonalBalance,
    DateOnly ActiveFrom,
    DateOnly? ActiveTo,
    long Balance);

/// <summary>The details of the bank account (R-0029 FR-1, FR-6) with a current TOTP code, amounts in rials.
/// <c>BankBalance</c> is what the bank shows on the first day and <c>BuildingBalance</c> how much of it is the
/// building's.</summary>
public sealed record SaveBankAccountRequest(
    long BankId,
    string? AccountNumber,
    string? BranchName,
    string? BranchCode,
    IReadOnlyList<string?>? HolderNames,
    string? Iban,
    string? CardNumber,
    long Reserve,
    long BankBalance,
    long BuildingBalance,
    string? TotpCode,
    long? ApprovalId = null);

/// <summary>Puts a new bank account in the place of the current one from <c>Date</c> on: not after today, and not before the
/// last entry of the current account. All its money moves to the new one, fund by fund.</summary>
public sealed record ReplaceBankAccountRequest(DateOnly Date, SaveBankAccountRequest Account);

/// <summary>A change of the bank account, shown to the auditor until <c>ShownUntil</c> (R-0029 FR-4). The numbers are masked;
/// <c>Fields</c> names what changed.</summary>
public sealed record BankAccountChange(
    DateTimeOffset ChangedAt,
    DateTimeOffset ShownUntil,
    string? ChangedBy,
    BankAccountAction Action,
    long AccountId,
    IReadOnlyList<MaskedNumber> From,
    IReadOnlyList<MaskedNumber> To,
    IReadOnlyList<string> Fields);

/// <summary>A fund's money in the bank and the cash box, and what it owes to managers, in rials.</summary>
public sealed record FundMoney(FundCode Fund, long Bank, long Cash, long OwedToManagers);

/// <summary>What was recorded for one block only, over all years, by fund (R-0028 FR-7). <c>Charged</c> is all its income,
/// <c>Collected</c> the part that was received, <c>Left</c> is <c>Charged</c> less <c>Spent</c>. Below zero it was paid from
/// the shared money.</summary>
public sealed record BlockMoney(BlockReference Block, FundCode Fund, long Charged, long Collected, long Spent, long Left);

/// <summary>The building's money now (R-0012): <c>BankAccount</c> is null until one is added. <c>Blocks</c> is empty while the
/// building has one block.</summary>
public sealed record MoneyOverview(
    BankAccountItem? BankAccount,
    long BankBalance,
    long CashBalance,
    long OwedToManagers,
    IReadOnlyList<FundMoney> Funds,
    IReadOnlyList<BlockMoney> Blocks);

/// <summary>An amount of one fund, in rials.</summary>
public sealed record FundAmount(FundCode Fund, long Amount);

/// <summary>Cash put in the bank: what each fund had in the cash box moves to its share of the bank.</summary>
public sealed record DepositCashRequest(DateOnly Date, IReadOnlyList<FundAmount>? Amounts, string? Note = null);

/// <summary>Moves <c>Amount</c> between funds inside the bank account or the cash box (<c>HeldIn</c>), by a recorded
/// decision.</summary>
public sealed record MoveBetweenFundsRequest(
    DateOnly Date, long DecisionId, FundCode From, FundCode To, long Amount, MoneyAccountKind HeldIn, string? Note = null);

/// <summary>Takes a record back with an entry of its own <c>Date</c>, on or after the record's.</summary>
public sealed record ReverseRecordRequest(DateOnly Date, string? Reason);

/// <summary>The entry that took a record back.</summary>
public sealed record RecordReversal(long JournalEntryId, DateOnly Date, string Reason);

/// <summary>A move of money. <c>Amounts</c> are by fund: what moved, or for a move between funds what the fund lost (below
/// zero) or got. An empty <c>Description</c> means the kind says it all. A replacement of the bank account is not
/// reversed.</summary>
public sealed record TransferItem(
    long Id,
    TransferKind Kind,
    DateOnly Date,
    long Amount,
    string Description,
    IReadOnlyList<FundAmount> Amounts,
    long? DecisionId,
    long JournalEntryId,
    RecordReversal? Reversal);
