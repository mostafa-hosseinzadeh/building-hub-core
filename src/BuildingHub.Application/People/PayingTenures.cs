using BuildingHub.Application.Common;
using BuildingHub.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Application.People;

/// <summary>A tenure as the money side shows it, with the names of who pays: the owners, the largest share first, or the
/// contact of a residency.</summary>
internal sealed record PayingTenure(long Id, long ApartmentId, TenureKind Kind, IReadOnlyList<string> Payers)
{
    public static async Task<Dictionary<long, PayingTenure>> FindAsync(IAppDb db, IEnumerable<long> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.Distinct().ToList();
        var tenures = await db.Tenures.AsNoTracking().Include(t => t.CoOwners).Where(t => wanted.Contains(t.Id)).ToListAsync(cancellationToken);
        var partyIds = tenures.SelectMany(PartiesOf).Distinct().ToList();
        var names = await db.Parties.AsNoTracking().Where(p => partyIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.DisplayName, cancellationToken);
        return tenures.ToDictionary(t => t.Id, t => new PayingTenure(t.Id, t.ApartmentId, t.Kind, [.. PartiesOf(t).Select(id => names[id])]));

        static IEnumerable<long> PartiesOf(Tenure tenure) => tenure.Kind == TenureKind.Ownership
            ? tenure.CoOwners.OrderByDescending(c => c.SharePercent).ThenBy(c => c.PartyId).Select(c => c.PartyId)
            : tenure.ContactPartyId is { } contact ? [contact] : [];
    }
}
