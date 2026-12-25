using System.Text.Json.Serialization;

namespace BuildingHub.Contracts.People;

[JsonConverter(typeof(JsonStringEnumConverter<TenureKind>))]
public enum TenureKind
{
    Ownership,
    Residency,
}

/// <summary>A natural person (حقیقی) or a company or organisation (حقوقی).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PartyKind>))]
public enum PartyKind
{
    Real,
    Legal,
}

/// <summary>A building's record of a person or company (ADR 0021, R-0023 FR-6). <c>Linked</c> says whether a verified
/// person accepted the record: its name and mobile are then theirs and the manager cannot change them. <c>IsMine</c>
/// marks the signed-in user's own record. Users with a limited scope (past managers, owners, residents) get the
/// mobile, national code and email only for their own record (R-0004 FR-4). <c>AwaitingConfirmation</c> tells the
/// manager and the auditor that someone accepted the record's invitation under a different name and waits for the
/// manager (R-0023 AC-8); <c>GET .../parties/{id}/invitation</c> gives the names.</summary>
public sealed record PartySummary(
    long Id,
    PartyKind Kind,
    string? FirstName,
    string? LastName,
    string? LegalName,
    string DisplayName,
    string? Mobile,
    string? NationalCode,
    string? Email,
    bool Linked,
    bool IsMine,
    bool AwaitingConfirmation = false);

/// <summary>Creates or changes a record. A Real record takes a first and a last name; a Legal record a legal name. The
/// mobile is stored in its normalised form; the national code (10 digits, Real) or national ID (11 digits, Legal) is
/// checked.</summary>
public sealed record SavePartyRequest(
    PartyKind Kind,
    string? FirstName,
    string? LastName,
    string? LegalName,
    string? Mobile,
    string? NationalCode,
    string? Email);

/// <summary>The saved record, and the building's other records with the same national code, as a warning: the save is
/// not refused (ADR 0021 point 1).</summary>
public sealed record SavePartyResponse(PartySummary Party, IReadOnlyList<PartyReference> SameNationalCode);

public sealed record PartyReference(long Id, string DisplayName);

/// <summary>Asks whether a verified person holds a mobile, before recording it (R-0023 FR-6).</summary>
public sealed record MobileLookupRequest(string Mobile);

/// <summary>The verified person's name only, when one holds the mobile; <c>RemainingToday</c> is what is left of the
/// manager's daily lookups (AC-5).</summary>
public sealed record MobileLookupResponse(bool Found, string? FirstName, string? LastName, int RemainingToday);

/// <summary>Merges the record into <c>IntoId</c>, another record of the same kind in the building: its tenures and its
/// link move to the survivor, and it is deleted (ADR 0021 point 9). What makes it a service provider moves too. A company,
/// or a record with payment details, needs a current <c>TotpCode</c>, because the merge changes where the building pays
/// (R-0027 FR-7).</summary>
public sealed record MergePartiesRequest(long IntoId, string? TotpCode = null, long? ApprovalId = null);

/// <summary>A co-owner and their share in percent, at most two decimals; the shares of a tenure total 100.</summary>
public sealed record CoOwnerShare(long PartyId, decimal SharePercent);

public sealed record CoOwnerItem(long PartyId, string DisplayName, decimal SharePercent);

/// <summary>
/// An ownership or residency of an apartment (R-0002 FR-2, FR-3). <c>ToDate</c> is the last day, inclusive, or null
/// while the tenure runs. A residency without a contact person is shown as "Resident of apartment N" (AC-4).
/// <c>ApartmentNumber</c> is written as pages show it, with the block's name when there are several (R-0028 FR-4).
/// </summary>
public sealed record TenureSummary(
    long Id,
    long ApartmentId,
    string ApartmentNumber,
    TenureKind Kind,
    DateOnly FromDate,
    DateOnly? ToDate,
    long? ContactPartyId,
    string? ContactPartyName,
    IReadOnlyList<CoOwnerItem> CoOwners);

/// <summary>
/// Creates a tenure. An ownership needs <c>CoOwners</c> and no contact; a residency takes an optional
/// <c>ContactPartyId</c> and no co-owners. <c>OwnerOccupied</c> (ownership only) also creates the residency for the
/// same dates, with the co-owner with the largest share as its contact (FR-4).
/// </summary>
public sealed record CreateTenureRequest(
    long ApartmentId,
    TenureKind Kind,
    DateOnly FromDate,
    DateOnly? ToDate,
    long? ContactPartyId,
    IReadOnlyList<CoOwnerShare>? CoOwners,
    bool OwnerOccupied = false);

/// <summary>The tenures one create request made: one, or two for an owner-occupied apartment.</summary>
public sealed record CreateTenureResponse(IReadOnlyList<TenureSummary> Tenures);

/// <summary>Corrects a tenure's dates and people; the apartment and the kind stay.</summary>
public sealed record UpdateTenureRequest(DateOnly FromDate, DateOnly? ToDate, long? ContactPartyId, IReadOnlyList<CoOwnerShare>? CoOwners);

/// <summary>Ends a tenure on <c>ToDate</c>, the last day, inclusive.</summary>
public sealed record EndTenureRequest(DateOnly ToDate);

/// <summary>A headcount period of an apartment (R-0002 FR-5). Zero is a valid count.</summary>
public sealed record HeadcountItem(long Id, long ApartmentId, DateOnly FromDate, DateOnly? ToDate, int Count);

public sealed record CreateHeadcountRequest(long ApartmentId, DateOnly FromDate, DateOnly? ToDate, int Count);

public sealed record UpdateHeadcountRequest(DateOnly FromDate, DateOnly? ToDate, int Count);

/// <summary>An explicit vacancy period of an apartment (R-0002 FR-6).</summary>
public sealed record VacancyItem(long Id, long ApartmentId, DateOnly FromDate, DateOnly? ToDate, string? Note);

public sealed record CreateVacancyRequest(long ApartmentId, DateOnly FromDate, DateOnly? ToDate, string? Note);

public sealed record UpdateVacancyRequest(DateOnly FromDate, DateOnly? ToDate, string? Note);

/// <summary>A run of days with the same occupancy: vacant without an active residency or inside a vacancy period;
/// <c>Headcount</c> is null where none was recorded.</summary>
public sealed record OccupancySegment(DateOnly FromDate, DateOnly ToDate, bool IsVacant, int? Headcount);

public sealed record OccupancyResponse(long ApartmentId, IReadOnlyList<OccupancySegment> Segments);
