using System.Text.Json.Serialization;

namespace BuildingHub.Contracts.Access;

/// <summary>The actions of a building that can be approved in the bot instead of entering a TOTP code (R-0021 FR-16).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ApprovalAction>))]
public enum ApprovalAction
{
    CloseFiscalYear,
    ReopenFiscalYear,
    ConfirmOpeningBalances,
    CorrectOpeningBalances,
    AddBankAccount,
    UpdateBankAccount,
    ReplaceBankAccount,
    AddPaymentDetail,
    UpdatePaymentDetail,
    MakeDefaultPaymentDetail,
    DeletePaymentDetail,
    MergeParties,
}

/// <summary>Asks for an approval of <paramref name="Action"/> in the linked chat. <paramref name="TargetId"/> is the id in
/// the action's address: the fiscal year, bank account, payment detail or merged record; for
/// <see cref="ApprovalAction.AddPaymentDetail"/> the provider, or null for the manager's own; null for the opening balances
/// and the first bank account.</summary>
public sealed record RequestApprovalRequest(ApprovalAction Action, long? TargetId = null);

[JsonConverter(typeof(JsonStringEnumConverter<ApprovalState>))]
public enum ApprovalState
{
    /// <summary>Not answered yet: ask again in a moment.</summary>
    Waiting,

    /// <summary>Approved: finish the sign-in, or send the action with the approval's id as its <c>approvalId</c>.</summary>
    Approved,

    /// <summary>Rejected in the chat, or another number was picked there.</summary>
    Rejected,

    /// <summary>Too old, replaced by a newer request, or used.</summary>
    Expired,
}

/// <summary>An approval as its page sees it. <paramref name="Number"/> is the number a sign-in page shows, to be picked in
/// the chat; null for an action.</summary>
public sealed record ApprovalResponse(long Id, ApprovalState State, DateTimeOffset ExpiresAt, int? Number = null);
