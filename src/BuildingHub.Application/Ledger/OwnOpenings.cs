using BuildingHub.Application.Access;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Domain.Charges;
using Microsoft.EntityFrameworkCore;
using FundCode = BuildingHub.Domain.Ledger.FundCode;
using JournalEntryKind = BuildingHub.Domain.Ledger.JournalEntryKind;

namespace BuildingHub.Application.Ledger;

/// <summary>
/// The opening debts and credits of the user's own tenures (R-0032 FR-8), with the last correction of each (FR-9). What a
/// figure was before is read from the opening entries, which never change; the reason of a correction may name others, so
/// it is not given.
/// </summary>
public sealed class OwnOpenings(IAppDb db, DataScopes scopes)
{
    public async Task<OwnOpeningBalances> GetAsync(CancellationToken cancellationToken)
    {
        var building = await db.Buildings.AsNoTracking().SingleAsync(cancellationToken);
        var own = building.IsLive ? (await scopes.OwnTenuresAsync(cancellationToken)).ToDictionary(t => t.TenureId, t => t.ApartmentId) : [];
        if (own.Count == 0)
        {
            return new OwnOpeningBalances(building.GoLiveDate, []);
        }

        var ids = own.Keys.ToList();
        var since = await db.Obligations.AsNoTracking()
            .Where(o => o.Kind == ObligationKind.Opening && !o.IsCancelled && ids.Contains(o.TenureId))
            .ToDictionaryAsync(o => (o.TenureId, o.Fund), o => new { o.DueDate, o.PaidRials }, cancellationToken);
        var items = new List<OwnOpeningItem>();
        foreach (var (key, amounts) in await HistoriesAsync(ids, cancellationToken))
        {
            var last = amounts[^1].Rials;
            var changed = amounts.FindLastIndex(a => a.Rials != last) + 1;
            var debt = key.Kind == OwnOpeningKind.Debt ? since.GetValueOrDefault((key.TenureId, key.Fund)) : null;
            items.Add(new OwnOpeningItem(
                key.TenureId,
                own[key.TenureId],
                key.Kind,
                (Contracts.Ledger.FundCode)(int)key.Fund,
                last,
                debt?.PaidRials ?? 0,
                debt?.DueDate,
                changed == 0 ? null : new OpeningCorrection(building.DateOf(amounts[changed].At), amounts[changed - 1].Rials)));
        }

        return new OwnOpeningBalances(building.GoLiveDate, [.. items.OrderBy(i => i.TenureId).ThenBy(i => i.Kind).ThenBy(i => i.Fund)]);
    }

    /// <summary>What each figure of the tenures was in every opening entry of its fund, the first one first. A correction posts
    /// a fund's entry anew with all its figures, or only reverses it when none is left.</summary>
    private async Task<Dictionary<Key, List<Amount>>> HistoriesAsync(List<long> tenureIds, CancellationToken cancellationToken)
    {
        var funds = await db.Funds.AsNoTracking().ToDictionaryAsync(f => f.Id, f => f.Code, cancellationToken);
        var entries = await db.JournalEntries.AsNoTracking()
            .Where(e => e.Kind == JournalEntryKind.Opening)
            .OrderBy(e => e.Id)
            .Select(e => new
            {
                e.PostedAt,
                // Only a correction has a reason.
                IsCorrection = e.Description != "",
                FundId = e.Lines.Select(l => l.FundId).First(),
                ReversedAt = db.JournalEntries.Where(r => r.ReversesEntryId == e.Id).Select(r => (DateTimeOffset?)r.PostedAt).FirstOrDefault(),
                Lines = e.Lines.Where(l => l.TenureId != null && tenureIds.Contains(l.TenureId.Value))
                    .Select(l => new { TenureId = l.TenureId!.Value, l.DebitRials, l.CreditRials }).ToList(),
            })
            .ToListAsync(cancellationToken);

        var histories = new Dictionary<Key, List<Amount>>();
        foreach (var fund in entries.GroupBy(e => funds[e.FundId]))
        {
            var versions = fund.ToList();
            var keys = versions.SelectMany(v => v.Lines).Select(l => new Key(l.TenureId, l.DebitRials > 0 ? OwnOpeningKind.Debt : OwnOpeningKind.Credit, fund.Key)).Distinct();
            foreach (var key in keys)
            {
                var amounts = versions.ConvertAll(v => new Amount(
                    v.PostedAt,
                    v.Lines.Where(l => l.TenureId == key.TenureId).Sum(l => key.Kind == OwnOpeningKind.Debt ? l.DebitRials : l.CreditRials)));
                if (versions[0].IsCorrection)
                {
                    amounts.Insert(0, new Amount(versions[0].PostedAt, 0));
                }

                if (versions[^1].ReversedAt is { } reversedAt)
                {
                    amounts.Add(new Amount(reversedAt, 0));
                }

                histories[key] = amounts;
            }
        }

        return histories;
    }

    private sealed record Key(long TenureId, OwnOpeningKind Kind, FundCode Fund);

    /// <summary>A figure from <c>At</c> on.</summary>
    private sealed record Amount(DateTimeOffset At, long Rials);
}
