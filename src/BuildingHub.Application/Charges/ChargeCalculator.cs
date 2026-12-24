using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BuildingHub.Application.Common;
using BuildingHub.Domain.Charges;
using BuildingHub.Domain.Charges.Allocation;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Ledger;
using BuildingHub.Domain.Rules;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Application.Charges;

/// <summary>A reason not to issue. <paramref name="Line"/> is the place of the line; null when it is about the whole
/// charge.</summary>
internal sealed record CalculationProblem(int? Line, AllocationProblem Problem);

/// <summary>The lines that could be split, and what is wrong with the others.</summary>
internal sealed record ChargeCalculation(DateRange Period, IReadOnlyList<AllocatedLine> Lines, IReadOnlyList<CalculationProblem> Problems)
{
    /// <summary>Identifies who owes what, to which fund and account and by which rule version: the same shares give the same
    /// text. Names and notes are not part of it.</summary>
    public string Fingerprint()
    {
        var text = new StringBuilder().Append(CultureInfo.InvariantCulture, $"{Period}");
        foreach (var line in Lines)
        {
            text.Append(CultureInfo.InvariantCulture, $"|{line.Line.Position};{line.Category.Id};{line.Category.Fund};{line.IncomeAccount};{line.Line.BlockId};{line.Version?.Id}");
            foreach (var share in line.Allocation.Shares)
            {
                text.Append(CultureInfo.InvariantCulture, $";{share.TenureId}:{share.Share.Rials}:{share.Rounding.Rials}:{share.Buffer.Rials}");
            }
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }
}

/// <summary>Splits the lines of a charge with what the building's records say now (R-0008 FR-3 to FR-8). It changes
/// nothing.</summary>
public sealed class ChargeCalculator(IAppDb db)
{
    /// <param name="period">The period of the charge.</param>
    /// <param name="lines">Its lines, saved or not.</param>
    /// <param name="toIssue">Tracks the rule versions, because issuing puts them in use: a change of one at the same moment then
    /// ends in a conflict.</param>
    /// <param name="cancellationToken">Cancels the queries.</param>
    internal async Task<ChargeCalculation> CalculateAsync(DateRange period, IEnumerable<ChargeLine> lines, bool toIssue, CancellationToken cancellationToken)
    {
        var ordered = lines.OrderBy(l => l.Position).ToList();
        if (ordered.Count == 0)
        {
            return new ChargeCalculation(period, [], [new CalculationProblem(null, new AllocationProblem(TextRules.Required))]);
        }

        var categoryIds = ordered.Select(l => l.CategoryId).Distinct().ToList();
        var categories = await db.CostCategories.AsNoTracking().Where(c => categoryIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, cancellationToken);
        var accounts = await db.Accounts.AsNoTracking().ToDictionaryAsync(a => a.Id, a => a.Code, cancellationToken);
        var versions = await VersionsAsync(ordered, period.End, toIssue, cancellationToken);
        var expenseIds = ordered.Select(l => l.ExpenseId).OfType<long>().Distinct().ToList();
        var reversed = await db.Expenses.AsNoTracking()
            .Where(e => expenseIds.Contains(e.Id) && db.JournalEntries.Any(r => r.ReversesEntryId == e.JournalEntryId))
            .Select(e => e.Id).ToListAsync(cancellationToken);
        var apartments = await FactsAsync(period, cancellationToken);

        var allocated = new List<AllocatedLine>();
        var problems = new List<CalculationProblem>();
        foreach (var line in ordered)
        {
            var category = categories[line.CategoryId];
            var version = line.RuleId is { } rule ? versions.GetValueOrDefault(rule) : null;
            var settings = line.RuleId is null ? line.Settings : version?.Settings;
            var refused = !category.IsActive || category.IncomeAccountId is null ? ChargeErrors.CategoryNotOffered
                : settings is null ? ChargeErrors.RuleNotInForce
                : settings.SplitMethod == SplitMethod.ManualList != line.Amount is null ? ChargeErrors.AmountMissing
                : line.ExpenseId is { } expense && reversed.Contains(expense) ? ChargeErrors.ExpenseReversed
                : null;
            if (refused is not null)
            {
                problems.Add(new CalculationProblem(line.Position, new AllocationProblem(refused)));
                continue;
            }

            var allocation = AllocationEngine.Allocate(
                new AllocationLine(
                    category.Payer,
                    line.BlockId,
                    settings!,
                    line.Amount ?? Money.Zero,
                    line.Apartments.Where(a => a.Amount is null).Select(a => a.ApartmentId).ToHashSet(),
                    line.Apartments.Where(a => a.Amount is not null).ToDictionary(a => a.ApartmentId, a => a.Amount!.Value)),
                apartments);
            if (allocation.IsSuccess)
            {
                allocated.Add(new AllocatedLine(line, category, accounts[category.IncomeAccountId!.Value], version, allocation));
            }
            else
            {
                problems.AddRange(allocation.Problems.Select(p => new CalculationProblem(line.Position, p)));
            }
        }

        // One entry holds the whole charge, and its lines have a largest amount.
        if (allocated.Sum(l => (decimal)(l.Allocation.Total + l.Allocation.TotalRounding + l.Allocation.TotalBuffer).Rials) > JournalLine.MaxAmount.Rials)
        {
            return new ChargeCalculation(period, [], [new CalculationProblem(null, new AllocationProblem(Domain.People.PeopleErrors.OutOfRange))]);
        }

        return new ChargeCalculation(period, allocated, problems);
    }

    /// <summary>The version of each rule in force on the last day, by rule.</summary>
    private async Task<Dictionary<long, RuleVersion>> VersionsAsync(List<ChargeLine> lines, DateOnly lastDay, bool tracked, CancellationToken cancellationToken)
    {
        var ruleIds = lines.Select(l => l.RuleId).OfType<long>().Distinct().ToList();
        return ruleIds.Count == 0
            ? []
            : await (tracked ? db.RuleVersions : db.RuleVersions.AsNoTracking())
                .Where(v => ruleIds.Contains(v.RuleId) && v.EffectiveFrom <= lastDay && (v.EffectiveTo == null || v.EffectiveTo >= lastDay))
                .ToDictionaryAsync(v => v.RuleId, cancellationToken);
    }

    private async Task<List<ApartmentFacts>> FactsAsync(DateRange period, CancellationToken cancellationToken)
    {
        var apartments = await db.Apartments.AsNoTracking().Include(a => a.AttributeValues).Where(a => a.IsActive).ToListAsync(cancellationToken);
        var tenures = (await db.Tenures.AsNoTracking()
            .Where(t => t.FromDate <= period.End && (t.ToDate == null || t.ToDate >= period.Start)).ToListAsync(cancellationToken)).ToLookup(t => t.ApartmentId);
        var vacancies = (await db.VacancyPeriods.AsNoTracking()
            .Where(v => v.FromDate <= period.End && (v.ToDate == null || v.ToDate >= period.Start)).ToListAsync(cancellationToken)).ToLookup(v => v.ApartmentId);
        var headcounts = (await db.Headcounts.AsNoTracking()
            .Where(h => h.FromDate <= period.End && (h.ToDate == null || h.ToDate >= period.Start)).ToListAsync(cancellationToken)).ToLookup(h => h.ApartmentId);
        return apartments.ConvertAll(a => ApartmentFacts.Create(period, a, [.. tenures[a.Id]], [.. vacancies[a.Id]], [.. headcounts[a.Id]]));
    }
}
