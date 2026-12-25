using BuildingHub.Application.Buildings;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Charges;
using BuildingHub.Contracts.Treasury;
using BuildingHub.Domain.Charges;
using BuildingHub.Domain.Charges.Allocation;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Ledger;
using BuildingHub.Domain.People;
using BuildingHub.Domain.Rules;
using Microsoft.EntityFrameworkCore;
using ApartmentWithoutShare = BuildingHub.Contracts.Charges.ApartmentWithoutShare;
using NoShareReason = BuildingHub.Contracts.Charges.NoShareReason;

namespace BuildingHub.Application.Charges;

/// <summary>The lines of charges and recurring charges: checks what the manager sends, and describes lines and shares in
/// answers.</summary>
public sealed class ChargeLines(IAppDb db)
{
    /// <summary>Far more than a statement can show; it bounds the work of one request.</summary>
    public const int MaxLines = 50;

    /// <summary>The lines asked for, or their errors on fields under <c>lines[n]</c>.</summary>
    internal async Task<Result<IReadOnlyList<ChargeLine>>> CreateAsync(IReadOnlyList<SaveChargeLine>? wanted, bool recurring, CancellationToken cancellationToken)
    {
        wanted ??= [];
        if (wanted.Count > MaxLines)
        {
            return new DomainError(PeopleErrors.OutOfRange, "lines");
        }

        var categories = await db.CostCategories.AsNoTracking().ToDictionaryAsync(c => c.Id, cancellationToken);
        var blocks = await db.Blocks.AsNoTracking().Select(b => b.Id).ToListAsync(cancellationToken);
        var apartments = await db.Apartments.AsNoTracking().ToDictionaryAsync(a => a.Id, a => a.BlockId, cancellationToken);
        var rules = await db.Rules.AsNoTracking().Where(r => r.Category == RuleCategory.Financial).ToDictionaryAsync(r => r.Id, r => r.BlockId, cancellationToken);
        var expenseIds = wanted.Select(l => l?.ExpenseId).OfType<long>().ToList();
        var expenses = await db.Expenses.AsNoTracking().Where(e => expenseIds.Contains(e.Id)).Select(e => e.Id).ToListAsync(cancellationToken);

        var errors = new List<DomainError>();
        var lines = new List<ChargeLine>();
        for (var i = 0; i < wanted.Count; i++)
        {
            if (wanted[i] is not { } line)
            {
                errors.Add(new DomainError(TextRules.Required, $"lines[{i}]"));
                continue;
            }

            var created = ChargeLine.Create(ToDomain(line), i, recurring);
            errors.AddRange(created.Errors.Concat(References(line)).Select(e => e.Under($"lines[{i}]")));
            if (created.IsSuccess)
            {
                lines.Add(created.Value);
            }
        }

        return errors.Count == 0 ? lines : Result.Failure<IReadOnlyList<ChargeLine>>(errors);

        IEnumerable<DomainError> References(SaveChargeLine line)
        {
            if (!categories.TryGetValue(line.CategoryId, out var category))
            {
                yield return new DomainError(PeopleErrors.UnknownReference, "categoryId");
            }
            else if (!category.IsActive || category.IncomeAccountId is null)
            {
                yield return new DomainError(ChargeErrors.CategoryNotOffered, "categoryId");
            }

            if (line.BlockId is { } block && !blocks.Contains(block))
            {
                yield return new DomainError(PeopleErrors.UnknownReference, "blockId");
            }

            // A line for the whole building follows building rules only, one for a block also that block's (R-0028 FR-6).
            if (line.RuleId is { } rule && !(rules.TryGetValue(rule, out var ruleBlock) && (ruleBlock is null || ruleBlock == line.BlockId)))
            {
                yield return new DomainError(PeopleErrors.UnknownReference, "ruleId");
            }

            if (line.ExpenseId is { } expense && !expenses.Contains(expense))
            {
                yield return new DomainError(PeopleErrors.UnknownReference, "expenseId");
            }

            if ((line.ExemptApartmentIds ?? []).Any(IsUnknown))
            {
                yield return new DomainError(PeopleErrors.UnknownReference, "exemptApartmentIds");
            }

            if ((line.ApartmentAmounts ?? []).Any(a => IsUnknown(a?.ApartmentId ?? 0)))
            {
                yield return new DomainError(PeopleErrors.UnknownReference, "apartmentAmounts");
            }

            bool IsUnknown(long id) => !apartments.TryGetValue(id, out var its) || (line.BlockId is { } only && its != only);
        }
    }

    internal async Task<IReadOnlyList<ChargeLineItem>> DescribeAsync(IEnumerable<ChargeLine> lines, CancellationToken cancellationToken)
    {
        var ordered = lines.OrderBy(l => l.Position).ToList();
        var categoryIds = ordered.Select(l => l.CategoryId).Distinct().ToList();
        var categories = await db.CostCategories.AsNoTracking().Where(c => categoryIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, cancellationToken);
        var rules = await RulesAsync(ordered.Select(l => (l.RuleId, l.RuleVersionId)), cancellationToken);
        var blocks = await ShownBlocks.ByIdAsync(db, cancellationToken);
        return ordered.ConvertAll(l =>
        {
            var category = categories[l.CategoryId];
            return new ChargeLineItem(
                l.Id,
                new CostCategoryReference(category.Id, category.NameFa, category.NameEn),
                (Contracts.Charges.PayerRole)(int)category.Payer,
                (Contracts.Ledger.FundCode)(int)category.Fund,
                blocks.Find(l.BlockId),
                l.Amount?.Rials,
                rules(l.RuleId, l.RuleVersionId),
                Settings(l.Settings),
                l.ExpenseId,
                [.. l.Apartments.Where(a => a.Amount is null).Select(a => a.ApartmentId).Order()],
                [.. l.Apartments.Where(a => a.Amount is not null).OrderBy(a => a.ApartmentId).Select(a => new Contracts.Charges.ApartmentAmount(a.ApartmentId, a.Amount!.Value.Rials))],
                l.Note);
        });
    }

    internal async Task<ChargePreview> PreviewAsync(ChargeCalculation calculation, CancellationToken cancellationToken)
    {
        var tenures = await TenuresAsync(calculation.Lines.SelectMany(l => l.Allocation.Shares).Select(s => s.TenureId), cancellationToken);
        var apartments = await ApartmentsAsync(cancellationToken);
        var rules = await RulesAsync(calculation.Lines.Select(l => (l.Line.RuleId, l.Version?.Id)), cancellationToken);
        List<ChargeLineShares> lines = [.. calculation.Lines.Select(l => new ChargeLineShares(
            l.Line.Position,
            Settings(l.Version?.Settings ?? l.Line.Settings)!,
            rules(l.Line.RuleId, l.Version?.Id),
            l.Allocation.TotalWeight,
            l.Allocation.Total.Rials,
            l.Allocation.TotalRounding.Rials,
            l.Allocation.TotalBuffer.Rials,
            [.. l.Allocation.Shares.Select(s => Share(s.ApartmentId, apartments[s.ApartmentId], tenures[s.TenureId], s.Weight, s.Basis, s.Share, s.Rounding, s.Buffer))],
            [.. l.Allocation.WithoutShare.Select(a => new ApartmentWithoutShare(a.ApartmentId, apartments[a.ApartmentId], (NoShareReason)(int)a.Reason))]))];
        return new ChargePreview(
            calculation.Problems.Count == 0 ? calculation.Fingerprint() : null,
            Totals(calculation.Lines.Zip(lines, (l, shares) => (l.Category.Fund, shares))),
            lines,
            [.. calculation.Problems.Select(p => new ChargeProblem(
                p.Problem.Code,
                p.Line,
                p.Problem.ApartmentId,
                p.Problem.ApartmentId is { } id ? apartments.GetValueOrDefault(id) : null,
                p.Problem.Days?.Start,
                p.Problem.Days?.End))]);
    }

    /// <summary>The shares of an issued charge as they were stored.</summary>
    internal async Task<(ChargeTotals Totals, IReadOnlyList<ChargeLineShares> Lines)> IssuedAsync(ChargeBatch batch, CancellationToken cancellationToken)
    {
        var ordered = batch.Lines.OrderBy(l => l.Position).ToList();
        var lineIds = ordered.ConvertAll(l => l.Id);
        var shares = (await db.ChargeLineShares.AsNoTracking().Where(s => lineIds.Contains(s.ChargeLineId)).OrderBy(s => s.Id).ToListAsync(cancellationToken))
            .ToLookup(s => s.ChargeLineId);
        var categoryIds = ordered.ConvertAll(l => l.CategoryId);
        var funds = await db.CostCategories.AsNoTracking().Where(c => categoryIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Fund, cancellationToken);
        var tenures = await TenuresAsync(shares.SelectMany(s => s).Select(s => s.TenureId), cancellationToken);
        var apartments = await ApartmentsAsync(cancellationToken);
        var rules = await RulesAsync(ordered.Select(l => (l.RuleId, l.RuleVersionId)), cancellationToken);
        var lines = ordered.ConvertAll(l =>
        {
            var own = shares[l.Id].ToList();
            return new ChargeLineShares(
                l.Position,
                Settings(l.Settings)!,
                rules(l.RuleId, l.RuleVersionId),
                own.Sum(s => s.Weight),
                own.Sum(s => s.Share.Rials),
                own.Sum(s => s.Rounding.Rials),
                own.Sum(s => s.Buffer.Rials),
                [.. own.Select(s => Share(s.ApartmentId, apartments[s.ApartmentId], tenures[s.TenureId], s.Weight, s.Basis, s.Share, s.Rounding, s.Buffer))],
                []);
        });
        return (Totals(ordered.Zip(lines, (l, described) => (funds[l.CategoryId], described))), lines);
    }

    /// <summary>The numbers of all apartments with their blocks, as people read them.</summary>
    internal async Task<IReadOnlyDictionary<long, string>> ApartmentsAsync(CancellationToken cancellationToken)
    {
        var blocks = await ShownBlocks.ByIdAsync(db, cancellationToken);
        return (await db.Apartments.AsNoTracking().Select(a => new { a.Id, a.BlockId, a.Number }).ToListAsync(cancellationToken))
            .ToDictionary(a => a.Id, a => ApartmentLabel.Of(blocks.Find(a.BlockId)?.Name, a.Number));
    }

    private static ChargeTotals Totals(IEnumerable<(FundCode Fund, ChargeLineShares Line)> lines)
    {
        var all = lines.ToList();
        var funds = all.Select(l => (l.Fund, Amount: l.Line.Share + l.Line.Rounding))
            .Concat(all.Select(l => (Fund: FundCode.ShortfallCoverage, Amount: l.Line.Buffer)))
            .GroupBy(f => f.Fund, f => f.Amount)
            .Select(g => (Fund: g.Key, Amount: g.Sum()))
            .Where(f => f.Amount > 0)
            .OrderBy(f => f.Fund)
            .Select(f => new FundAmount((Contracts.Ledger.FundCode)(int)f.Fund, f.Amount))
            .ToList();
        return new ChargeTotals(
            funds.Sum(f => f.Amount), all.SelectMany(l => l.Line.Shares).Where(s => s.Share + s.Rounding + s.Buffer > 0).Select(s => s.TenureId).Distinct().Count(), funds);
    }

    private static ChargeShare Share(
        long apartmentId, string apartment, PayingTenure tenure, decimal weight, IReadOnlyList<ShareBasis> basis, Money share, Money rounding, Money buffer) => new(
        apartmentId,
        apartment,
        tenure.Id,
        (Contracts.People.TenureKind)(int)tenure.Kind,
        tenure.Payers,
        weight,
        [.. basis.Select(b => new ShareDays(b.Days.Start, b.Days.End, b.Value, b.IsVacant))],
        share.Rials,
        rounding.Rials,
        buffer.Rials);

    private async Task<Dictionary<long, PayingTenure>> TenuresAsync(IEnumerable<long> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.Distinct().ToList();
        var tenures = await db.Tenures.AsNoTracking().Include(t => t.CoOwners).Where(t => wanted.Contains(t.Id)).ToListAsync(cancellationToken);
        var partyIds = tenures.SelectMany(PartiesOf).Distinct().ToList();
        var names = await db.Parties.AsNoTracking().Where(p => partyIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.DisplayName, cancellationToken);
        return tenures.ToDictionary(t => t.Id, t => new PayingTenure(t.Id, t.Kind, [.. PartiesOf(t).Select(id => names[id])]));

        static IEnumerable<long> PartiesOf(Tenure tenure) => tenure.Kind == TenureKind.Ownership
            ? tenure.CoOwners.OrderByDescending(c => c.SharePercent).ThenBy(c => c.PartyId).Select(c => c.PartyId)
            : tenure.ContactPartyId is { } contact ? [contact] : [];
    }

    private async Task<Func<long?, long?, ChargeRuleReference?>> RulesAsync(IEnumerable<(long? RuleId, long? VersionId)> wanted, CancellationToken cancellationToken)
    {
        var all = wanted.ToList();
        var ruleIds = all.Select(w => w.RuleId).OfType<long>().Distinct().ToList();
        var versionIds = all.Select(w => w.VersionId).OfType<long>().Distinct().ToList();
        var names = await db.Rules.AsNoTracking().Where(r => ruleIds.Contains(r.Id)).Select(r => new { r.Id, r.NameFa, r.NameEn }).ToDictionaryAsync(r => r.Id, cancellationToken);
        var numbers = await db.RuleVersions.AsNoTracking().Where(v => versionIds.Contains(v.Id)).ToDictionaryAsync(v => v.Id, v => v.Number, cancellationToken);
        return (ruleId, versionId) => ruleId is { } id
            ? new ChargeRuleReference(id, names[id].NameFa, names[id].NameEn, versionId, versionId is { } version ? numbers[version] : null)
            : null;
    }

    private static ChargeLineInput ToDomain(SaveChargeLine line) => new(
        line.CategoryId,
        line.BlockId,
        line.Amount,
        line.RuleId,
        Rules.BuildingRules.Settings(line.Settings),
        line.ExpenseId,
        line.Note,
        line.ExemptApartmentIds ?? [],
        [.. (line.ApartmentAmounts ?? []).Select(a => new Domain.Charges.ApartmentAmount(a?.ApartmentId ?? 0, a?.Amount ?? 0))]);

    private static Contracts.Rules.RuleSettings? Settings(RuleSettings? settings) => Rules.BuildingRules.Settings(settings);

    private sealed record PayingTenure(long Id, TenureKind Kind, IReadOnlyList<string> Payers);
}
