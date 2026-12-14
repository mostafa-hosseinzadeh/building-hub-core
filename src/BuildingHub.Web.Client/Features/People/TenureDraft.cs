using BuildingHub.Contracts.People;
using BuildingHub.Web.Client.Formatting;

namespace BuildingHub.Web.Client.Features.People;

/// <summary>One co-owner row as typed: the person and the share in percent.</summary>
public sealed class CoOwnerDraft
{
    public long? PersonId { get; set; }

    public string? Share { get; set; }
}

/// <summary>
/// A new or corrected tenure as typed (R-0002 FR-2 to FR-4). An ownership names co-owners whose shares total 100
/// (AC-1); a residency may name a contact. The server checks overlaps (FR-8, AC-2).
/// </summary>
public sealed class TenureDraft
{
    public long? Id { get; init; }

    public TenureKind Kind { get; init; }

    public DateOnly? FromDate { get; set; }

    public DateOnly? ToDate { get; set; }

    public long? ContactPersonId { get; set; }

    public List<CoOwnerDraft> CoOwners { get; } = [];

    /// <summary>Records the matching residency too, with the largest owner as contact (FR-4). New ownerships only.</summary>
    public bool OwnerOccupied { get; set; }

    public bool IsNew => Id is null;

    /// <summary>The sum of the shares typed so far; rows that do not parse count as zero.</summary>
    public decimal ShareTotal => CoOwners.Sum(c => NumberText.TryParseDecimal(c.Share, out var share) ? share : 0);

    public bool SharesComplete =>
        CoOwners.Count > 0 && CoOwners.All(c => c.PersonId is not null && NumberText.TryParseDecimal(c.Share, out _)) && ShareTotal == 100;

    public bool IsValid => FromDate is not null && (Kind == TenureKind.Residency || SharesComplete);

    public static TenureDraft New(TenureKind kind, DateOnly? from)
    {
        var draft = new TenureDraft { Kind = kind, FromDate = from };
        if (kind == TenureKind.Ownership)
        {
            draft.CoOwners.Add(new CoOwnerDraft { Share = "100" });
        }

        return draft;
    }

    public static TenureDraft From(TenureSummary tenure)
    {
        ArgumentNullException.ThrowIfNull(tenure);
        var draft = new TenureDraft
        {
            Id = tenure.Id,
            Kind = tenure.Kind,
            FromDate = tenure.FromDate,
            ToDate = tenure.ToDate,
            ContactPersonId = tenure.ContactPersonId,
        };
        draft.CoOwners.AddRange(tenure.CoOwners.Select(c => new CoOwnerDraft { PersonId = c.PersonId, Share = NumberText.Format(c.SharePercent) }));
        return draft;
    }

    public CreateTenureRequest ToCreateRequest(long apartmentId) =>
        new(apartmentId, Kind, FromDate!.Value, ToDate, Kind == TenureKind.Residency ? ContactPersonId : null, Shares(), Kind == TenureKind.Ownership && OwnerOccupied);

    public UpdateTenureRequest ToUpdateRequest() =>
        new(FromDate!.Value, ToDate, Kind == TenureKind.Residency ? ContactPersonId : null, Shares());

    private List<CoOwnerShare>? Shares() =>
        Kind == TenureKind.Ownership
            ? CoOwners.Select(c => new CoOwnerShare(c.PersonId ?? 0, NumberText.TryParseDecimal(c.Share, out var share) ? share : 0)).ToList()
            : null;
}
