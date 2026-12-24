using BuildingHub.Application.Common;
using BuildingHub.Domain.Ledger;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Application.Ledger;

/// <summary>An entry that is not what was posted: the broken rule, the fiscal year and the entry number.</summary>
public sealed record SealFinding(string Rule, string FiscalYear, long Number);

/// <summary>Where a check of a building's seals goes on: after entry <paramref name="Number"/> of a fiscal year.</summary>
public sealed record SealPosition(long FiscalYear, long Number);

/// <summary>What one step of the check read and found; <paramref name="Next"/> is null when the building is done.</summary>
public sealed record SealCheckStep(int Checked, IReadOnlyList<SealFinding> Findings, SealPosition? Next);

/// <summary>Compares the posted entries of the current building with their signed copies (R-0030 FR-3), a limited number
/// at a time so the job can stop in between. A finding means that rows were changed around the application, or that a
/// key is missing: see the jobs runbook in docs/deployment/README.md.</summary>
public sealed class LedgerSealCheck(IAppDb db, ILedgerSealKeys keys, ILedgerSealHeads heads, ITenantContext tenant)
{
    /// <summary>How many entries one step reads.</summary>
    public const int BatchSize = 500;

    public const string EntryChanged = "entry_changed";
    public const string EntryMissing = "entry_missing";
    public const string SealMissing = "seal_missing";
    public const string SignatureBroken = "signature_broken";
    public const string ChainBroken = "chain_broken";
    public const string KeyMissing = "key_missing";
    public const string NumberGap = "number_gap";
    public const string EndRemoved = "end_removed";
    public const string YearRemoved = "year_removed";

    /// <summary>Checks the next entries after <paramref name="from"/>, or the first ones of the building.</summary>
    public async Task<SealCheckStep> StepAsync(SealPosition? from, CancellationToken cancellationToken)
    {
        var building = tenant.TenantId ?? throw new InvalidOperationException("Seals are checked in a building.");
        var findings = new List<SealFinding>();
        var start = from?.FiscalYear ?? 0;
        var year = await db.FiscalYears.AsNoTracking().Include(y => y.Numbers).Where(y => y.Id >= start).OrderBy(y => y.Id).FirstOrDefaultAsync(cancellationToken);
        if (year is null)
        {
            await FindRemovedYearsAsync(building, findings, cancellationToken);
            return new SealCheckStep(0, findings, null);
        }

        // An entry, its copy and the counter are committed together, so up to the counter read first both must be there,
        // while entries posted during the check are left for the next one.
        var last = from is not null && from.FiscalYear == year.Id ? from.Number : 0;
        var end = year.Numbers.NextNumber - 1;
        var seals = await db.EntrySeals.AsNoTracking().Where(s => s.FiscalYearId == year.Id && s.Number > last && s.Number <= end)
            .OrderBy(s => s.Number).Take(BatchSize).ToListAsync(cancellationToken);
        var entries = await db.JournalEntries.AsNoTracking().Include(e => e.Lines).Where(e => e.FiscalYearId == year.Id && e.Number > last && e.Number <= end)
            .OrderBy(e => e.Number).Take(BatchSize).ToListAsync(cancellationToken);

        // When one list was cut off, the other may go further: only the part both cover is compared.
        var covered = Math.Min(
            seals.Count == BatchSize ? seals[^1].Number : end,
            entries.Count == BatchSize ? entries[^1].Number : end);
        var accounts = await db.Accounts.AsNoTracking().ToDictionaryAsync(a => a.Id, a => a.Code, cancellationToken);
        var funds = await db.Funds.AsNoTracking().ToDictionaryAsync(f => f.Id, f => f.Code, cancellationToken);
        var previous = await db.EntrySeals.AsNoTracking().SingleOrDefaultAsync(s => s.FiscalYearId == year.Id && s.Number == last, cancellationToken);
        var (sealOf, entryOf) = (seals.ToLookup(s => s.Number), entries.ToLookup(e => e.Number));
        var numbers = seals.Select(s => s.Number).Union(entries.Select(e => e.Number)).Where(n => n <= covered).Order().ToList();
        var expected = last + 1;
        foreach (var number in numbers)
        {
            if (number != expected)
            {
                Add(NumberGap, expected);
            }

            expected = number + 1;
            var (seal, entry) = (sealOf[number].FirstOrDefault(), entryOf[number].FirstOrDefault());
            if (seal is null)
            {
                Add(SealMissing, number);
            }
            else
            {
                CheckSeal(seal, entry);
            }

            previous = seal;
        }

        if (covered < end)
        {
            return new SealCheckStep(numbers.Count, findings, new SealPosition(year.Id, covered));
        }

        if (expected <= end)
        {
            Add(NumberGap, expected);
        }

        await CompareWithLastCheckAsync(cancellationToken);
        return new SealCheckStep(numbers.Count, findings, new SealPosition(year.Id + 1, 0));

        void Add(string rule, long number) => findings.Add(new SealFinding(rule, year.Label, number));

        void CheckSeal(EntrySeal seal, JournalEntry? entry)
        {
            var verified = keys.Verify(seal.KeyId, seal.SignedText, seal.Signature);
            if (verified is not true)
            {
                Add(verified is null ? KeyMissing : SignatureBroken, seal.Number);
            }
            else if (entry is not null && !seal.IsCopyOf(entry, accounts, funds))
            {
                Add(EntryChanged, seal.Number);
            }

            if (entry is null)
            {
                Add(EntryMissing, seal.Number);
            }

            // After a gap or a missing copy, which is reported itself, there is nothing to compare with.
            if ((seal.Number == 1 || previous?.Number == seal.Number - 1) && seal.PreviousSignature != previous?.Signature)
            {
                Add(ChainBroken, seal.Number);
            }
        }

        // The recorded end stays when it does not fit, so the finding comes back until someone looks into it.
        async Task CompareWithLastCheckAsync(CancellationToken token)
        {
            var recorded = (await heads.OfBuildingAsync(building, token)).FirstOrDefault(h => h.FiscalYear == year.Id);
            if (recorded is not null
                && !await db.EntrySeals.AnyAsync(s => s.FiscalYearId == year.Id && s.Number == recorded.Number && s.Signature == recorded.Signature, token))
            {
                Add(EndRemoved, recorded.Number);
                return;
            }

            var newest = await db.EntrySeals.AsNoTracking().Where(s => s.FiscalYearId == year.Id && s.Number <= end)
                .OrderByDescending(s => s.Number).FirstOrDefaultAsync(token);
            if (newest is not null && newest.Signature != recorded?.Signature)
            {
                await heads.RecordAsync(new SealHead(building, year.Id, newest.Number, newest.Signature), token);
            }
        }
    }

    private async Task FindRemovedYearsAsync(long building, List<SealFinding> findings, CancellationToken cancellationToken)
    {
        var recorded = await heads.OfBuildingAsync(building, cancellationToken);
        var years = await db.FiscalYears.AsNoTracking().Select(y => y.Id).ToListAsync(cancellationToken);
        findings.AddRange(recorded.Where(h => !years.Contains(h.FiscalYear))
            .Select(h => new SealFinding(YearRemoved, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"#{h.FiscalYear}"), h.Number)));
    }
}
