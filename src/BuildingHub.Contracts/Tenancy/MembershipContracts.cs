using System.Text.Json.Serialization;
using BuildingHub.Contracts.Access;

namespace BuildingHub.Contracts.Tenancy;

/// <summary>Where an invitation stands for the person it is shown to (ADR 0021 point 4).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<InvitationState>))]
public enum InvitationState
{
    /// <summary>The person may accept or decline it.</summary>
    Open,

    /// <summary>The person accepted under a name that differs from the recorded one; access waits for the manager.</summary>
    AwaitingConfirmation,
}

/// <summary>An invitation to a building, as the verified person sees it (R-0023 FR-7): the building, the roles the
/// record gives, and the name the building recorded, which may differ from the person's verified name.
/// <c>PartyId</c> names the invitation in <c>POST access/invitations/{partyId}/accept</c> and <c>.../decline</c>.</summary>
public sealed record InvitationItem(
    long PartyId,
    string? Route,
    string BuildingName,
    IReadOnlyList<Role> Roles,
    string RecordedFirstName,
    string RecordedLastName,
    InvitationState State);

/// <summary>What accepting did: <c>Joined</c> gives access at once; <c>AwaitingConfirmation</c> waits for the manager,
/// because the names differ (R-0023 AC-8).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<AcceptOutcome>))]
public enum AcceptOutcome
{
    Joined,
    AwaitingConfirmation,
}

public sealed record AcceptInvitationResponse(AcceptOutcome Outcome, string? Route);

/// <summary>Where a building's record stands as an invitation, for the building's manager (ADR 0021 point 4).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PartyInvitationStatus>))]
public enum PartyInvitationStatus
{
    /// <summary>A company, or a record without a mobile or without a role in the building.</summary>
    NotInvitable,

    /// <summary>Open to whoever verifies the mobile. Whether anyone has verified it yet is not shown, so that the
    /// status reveals no more than a lookup (ADR 0021 fault 4).</summary>
    Open,

    /// <summary>Accepted under a different name; the manager confirms or records that the number no longer belongs to
    /// the person.</summary>
    AwaitingConfirmation,

    /// <summary>The person declined; the manager may invite again.</summary>
    Declined,

    /// <summary>The manager recorded that the number no longer belonged to the person; the manager may invite again.</summary>
    Removed,

    /// <summary>Linked to a verified person, who is a member of the building.</summary>
    Linked,
}

/// <summary>A record's invitation for its manager. <c>BotLink</c> is the platform bot's link to send to the person,
/// carrying only the building's route as a greeting hint, null while the bot is not set up. The verified names are
/// given only while an acceptance waits for confirmation, beside the recorded name the manager already has.</summary>
public sealed record PartyInvitationResponse(
    long PartyId,
    PartyInvitationStatus Status,
    string? BotLink,
    string? VerifiedFirstName,
    string? VerifiedLastName);

/// <summary>"This number no longer belongs to this person" (R-0023 FR-7, AC-6): <c>NewMobile</c> is the new number,
/// or empty when it is not known.</summary>
public sealed record ReleaseNumberRequest(string? NewMobile);

/// <summary>The administrator's manual verification of a mobile, after checking it outside the system (ADR 0021 point
/// 2, fault 9). Without <c>UserId</c>, the account with that phone number is verified, or a new account without a
/// password is created; with it, that account takes the verified mobile. <c>Reason</c> says how the number was checked
/// and is kept in the audit trail.</summary>
public sealed record ManualVerificationRequest(string Mobile, string FirstName, string LastName, long? UserId, string Reason);

[JsonConverter(typeof(JsonStringEnumConverter<VerificationMethod>))]
public enum VerificationMethod
{
    Messenger,
    Manual,
}

public sealed record VerifiedPersonResponse(
    long Id,
    string Mobile,
    string FirstName,
    string LastName,
    long UserId,
    VerificationMethod Method,
    DateTimeOffset VerifiedAt);
