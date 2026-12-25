using BuildingHub.Application.Common;
using BuildingHub.Domain.Buildings;
using BuildingHub.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Application.Buildings;

/// <summary>An apartment stays in its block from the first charge that was issued to it for that block alone, reversed or
/// not (R-0028 FR-5): its debts and the block's money belong together.</summary>
internal static class FixedBlocks
{
    /// <summary>The refusal to move <paramref name="apartmentIds"/>, or null. Call it under the building's lock, so no charge is
    /// issued in between.</summary>
    public static async Task<DomainError?> CheckAsync(IAppDb db, IReadOnlyCollection<long> apartmentIds, CancellationToken cancellationToken)
    {
        var numbers = await db.Apartments.AsNoTracking()
            .Where(a => apartmentIds.Contains(a.Id)
                && db.ChargeLineShares.Any(s => s.ApartmentId == a.Id && db.ChargeLines.Any(l => l.Id == s.ChargeLineId && l.BlockId != null)))
            .OrderBy(a => a.Number).Select(a => a.Number)
            .ToListAsync(cancellationToken);
        return numbers.Count == 0 ? null : new DomainError(BuildingErrors.ApartmentBlockInUse) { Apartments = numbers };
    }
}
