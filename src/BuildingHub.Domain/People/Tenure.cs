using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.People;

public enum TenureKind
{
    Ownership,
    Residency,
}

/// <summary>A co-owner's share of an ownership tenure, in percent with at most two decimals.</summary>
public sealed record CoOwnerShare(long PartyId, decimal SharePercent);

/// <summary>
/// An ownership or residency of one apartment for a period (R-0002 FR-2, FR-3, ADR 0005). Debts and credit attach to
/// tenures, so they never pass to the next occupant. Tenures of one kind never overlap for an apartment (FR-8); the
/// application checks it and a database exclusion constraint guarantees it. <see cref="ToDate"/> is the last day,
/// inclusive; null while the tenure runs.
/// </summary>
public sealed class Tenure : TrackedEntity, ITenantOwned
{
    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public const decimal TotalShare = 100m;

    private readonly List<CoOwner> _coOwners = [];

    private Tenure()
    {
    }

    public long ApartmentId { get; private set; }

    public TenureKind Kind { get; private set; }

    public DateOnly FromDate { get; private set; }

    public DateOnly? ToDate { get; private set; }

    /// <summary>The known contact of a residency; null when the residents are not named (statements then say
    /// "Resident of apartment 5", R-0002 AC-4). Always null for an ownership.</summary>
    public long? ContactPartyId { get; private set; }

    /// <summary>The co-owners of an ownership; empty for a residency.</summary>
    public IReadOnlyCollection<CoOwner> CoOwners => _coOwners;

    public static Result<Tenure> CreateOwnership(long apartmentId, DateOnly fromDate, DateOnly? toDate, IReadOnlyList<CoOwnerShare>? coOwners)
    {
        var tenure = new Tenure { ApartmentId = apartmentId, Kind = TenureKind.Ownership };
        var errors = tenure.Apply(fromDate, toDate, null, coOwners);
        return errors.Count > 0 ? Result.Failure<Tenure>(errors) : tenure;
    }

    public static Result<Tenure> CreateResidency(long apartmentId, DateOnly fromDate, DateOnly? toDate, long? contactPartyId)
    {
        var tenure = new Tenure { ApartmentId = apartmentId, Kind = TenureKind.Residency };
        var errors = tenure.Apply(fromDate, toDate, contactPartyId, null);
        return errors.Count > 0 ? Result.Failure<Tenure>(errors) : tenure;
    }

    /// <summary>Corrects the dates and the people. Changes nothing when any value is invalid.</summary>
    public IReadOnlyList<DomainError> Change(DateOnly fromDate, DateOnly? toDate, long? contactPartyId, IReadOnlyList<CoOwnerShare>? coOwners)
    {
        var check = new Tenure { ApartmentId = ApartmentId, Kind = Kind };
        var errors = check.Apply(fromDate, toDate, contactPartyId, coOwners);
        if (errors.Count == 0)
        {
            Apply(fromDate, toDate, contactPartyId, coOwners);
        }

        return errors;
    }

    /// <summary>Ends the tenure on <paramref name="lastDay"/>, inclusive (a move-out or a sale).</summary>
    public IReadOnlyList<DomainError> End(DateOnly lastDay) =>
        Change(FromDate, lastDay, ContactPartyId, [.. _coOwners.Select(c => new CoOwnerShare(c.PartyId, c.SharePercent))]);

    public bool IsActiveOn(DateOnly date) => DatedPeriod.Contains(FromDate, ToDate, date);

    public bool Overlaps(Tenure other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return other.ApartmentId == ApartmentId && other.Kind == Kind && DatedPeriod.Overlaps(FromDate, ToDate, other.FromDate, other.ToDate);
    }

    /// <summary>The person an owner-occupied apartment's residency names: the co-owner with the largest share, the
    /// first one listed on a tie.</summary>
    public long? MainOwnerId() => _coOwners.OrderByDescending(c => c.SharePercent).FirstOrDefault()?.PartyId;

    private List<DomainError> Apply(DateOnly fromDate, DateOnly? toDate, long? contactPartyId, IReadOnlyList<CoOwnerShare>? coOwners)
    {
        var errors = new List<DomainError>();
        DatedPeriod.Validate(fromDate, toDate, "toDate", errors);
        if (Kind == TenureKind.Residency)
        {
            if (coOwners is { Count: > 0 })
            {
                errors.Add(new DomainError(PeopleErrors.NotApplicable, "coOwners"));
            }
        }
        else
        {
            if (contactPartyId is not null)
            {
                errors.Add(new DomainError(PeopleErrors.NotApplicable, "contactPartyId"));
            }

            ValidateShares(coOwners ?? [], errors);
        }

        if (errors.Count > 0)
        {
            return errors;
        }

        FromDate = fromDate;
        ToDate = toDate;
        ContactPartyId = contactPartyId;
        if (Kind == TenureKind.Ownership)
        {
            ReplaceCoOwners(coOwners!);
        }

        return errors;
    }

    /// <summary>Field errors first; the total is checked only when every share is valid on its own, so that the
    /// total's error is not a side effect of a single bad value.</summary>
    private static void ValidateShares(IReadOnlyList<CoOwnerShare> coOwners, List<DomainError> errors)
    {
        if (coOwners.Count == 0)
        {
            errors.Add(new DomainError(PeopleErrors.Required, "coOwners"));
            return;
        }

        var fieldErrors = errors.Count;
        for (var i = 0; i < coOwners.Count; i++)
        {
            var share = coOwners[i].SharePercent;
            if (share <= 0 || share > TotalShare || decimal.Round(share, 2) != share)
            {
                errors.Add(new DomainError(PeopleErrors.OutOfRange, $"coOwners[{i}].sharePercent"));
            }
        }

        if (coOwners.Select(c => c.PartyId).Distinct().Count() != coOwners.Count)
        {
            errors.Add(new DomainError(PeopleErrors.Duplicate, "coOwners"));
        }

        if (errors.Count == fieldErrors && coOwners.Sum(c => c.SharePercent) != TotalShare)
        {
            errors.Add(new DomainError(PeopleErrors.CoOwnerSharesNot100));
        }
    }

    /// <summary>Keeps the rows of people who stay (with their new share), removes the others and adds new ones.</summary>
    private void ReplaceCoOwners(IReadOnlyList<CoOwnerShare> coOwners)
    {
        _coOwners.RemoveAll(existing => coOwners.All(c => c.PartyId != existing.PartyId));
        foreach (var share in coOwners)
        {
            var existing = _coOwners.SingleOrDefault(c => c.PartyId == share.PartyId);
            if (existing is null)
            {
                _coOwners.Add(new CoOwner(share.PartyId, share.SharePercent));
            }
            else
            {
                existing.SetShare(share.SharePercent);
            }
        }
    }
}

/// <summary>One owner of an ownership tenure and their share (R-0002 FR-2). Co-owners settle their internal split
/// outside the system.</summary>
public sealed class CoOwner : TrackedEntity, ITenantOwned
{
    /// <inheritdoc/>
    public long TenantId { get; private set; }

    internal CoOwner(long partyId, decimal sharePercent)
    {
        PartyId = partyId;
        SharePercent = sharePercent;
    }

    private CoOwner()
    {
    }

    public long TenureId { get; private set; }

    public long PartyId { get; private set; }

    public decimal SharePercent { get; private set; }

    internal void SetShare(decimal sharePercent) => SharePercent = sharePercent;
}
