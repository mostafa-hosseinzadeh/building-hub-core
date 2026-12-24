using BuildingHub.Domain.Common;
using BuildingHub.Domain.People;
using BuildingHub.Domain.Rules;

namespace BuildingHub.Domain.Charges.Allocation;

/// <summary>
/// Splits a charge line among tenures (R-0008 FR-3 to FR-8, FR-12, FR-13; docs/domain/README.md, "Allocation
/// algorithm"). It only calculates: the same input always gives the same shares.
/// </summary>
public static class AllocationEngine
{
    // Weights are whole numbers, so nothing is lost: values have two decimals, and so has the vacancy percentage.
    private const int ValueScale = 100;
    private const int FullPercent = 100 * 100;

    /// <summary>Splits <paramref name="line"/> among the apartments of its block, or all of
    /// <paramref name="apartments"/>, which are the active ones of the building with the facts of one period.</summary>
    public static LineAllocation Allocate(AllocationLine line, IReadOnlyCollection<ApartmentFacts> apartments)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(apartments);
        CheckInput(line, apartments);

        // Ties are broken by this order.
        var charged = apartments.Where(a => line.BlockId is null || a.BlockId == line.BlockId)
            .OrderBy(a => a.Number.Length).ThenBy(a => a.Number, StringComparer.Ordinal).ThenBy(a => a.BlockId).ThenBy(a => a.ApartmentId)
            .ToList();
        var parts = new List<Part>();
        var without = new List<ApartmentWithoutShare>();
        var problems = new List<AllocationProblem>();
        if (line.Settings.SplitMethod == SplitMethod.ManualList)
        {
            problems.AddRange(line.ManualAmounts.Keys.Except(charged.Select(a => a.ApartmentId)).Order()
                .Select(id => new AllocationProblem(PeopleErrors.UnknownReference, id)));
        }

        foreach (var apartment in charged)
        {
            if (WhyNotCharged(line, apartment) is { } reason)
            {
                without.Add(new ApartmentWithoutShare(apartment.ApartmentId, reason));
                continue;
            }

            var own = PartsOf(line, apartment, problems);
            parts.AddRange(own);
            if (own.Count == 0 && problems.All(p => p.ApartmentId != apartment.ApartmentId))
            {
                without.Add(new ApartmentWithoutShare(
                    apartment.ApartmentId, CountedDays(line, apartment).Any(d => d.IsVacant) ? NoShareReason.Vacant : NoShareReason.NoResidents));
            }
        }

        if (problems.Count == 0 && parts.Count == 0)
        {
            problems.Add(new AllocationProblem(ChargeErrors.NobodyPays));
        }

        return problems.Count > 0
            ? new LineAllocation([], without, problems)
            : new LineAllocation([.. parts.Zip(Shares(line, parts), (part, share) => ToShare(line, part, share))], without, []);
    }

    private static void CheckInput(AllocationLine line, IReadOnlyCollection<ApartmentFacts> apartments)
    {
        var errors = new List<DomainError>();
        line.Settings.Validate(errors);
        if (errors.Count > 0)
        {
            throw new ArgumentException($"The settings are not valid: {errors[0].Code} on {errors[0].Field}.", nameof(line));
        }

        if (line.Settings.SplitMethod == SplitMethod.ManualList ? line.ManualAmounts.Values.Any(a => a.IsNegative) : !line.Amount.IsPositive)
        {
            throw new ArgumentException("The amount to split must be positive.", nameof(line));
        }

        if (apartments.Select(a => a.Period).Distinct().Count() > 1)
        {
            throw new ArgumentException("The facts of all apartments must be for one period.", nameof(apartments));
        }

        if (apartments.DistinctBy(a => a.ApartmentId).Count() != apartments.Count)
        {
            throw new ArgumentException("An apartment is listed twice.", nameof(apartments));
        }
    }

    private static NoShareReason? WhyNotCharged(AllocationLine line, ApartmentFacts apartment) =>
        line.ExemptApartmentIds.Contains(apartment.ApartmentId) ? NoShareReason.Exempt
        : line.Settings.SplitMethod == SplitMethod.ManualList && !line.ManualAmounts.GetValueOrDefault(apartment.ApartmentId).IsPositive ? NoShareReason.NotListed
        : null;

    /// <summary>Every day of the period, or only its last one when that decides.</summary>
    private static IEnumerable<ApartmentDays> CountedDays(AllocationLine line, ApartmentFacts apartment) =>
        line.Settings.Proration == Proration.DayBased
            ? apartment.Days
            : [apartment.Days[^1] with { Days = new DateRange(apartment.Period.End, apartment.Period.End) }];

    /// <summary>The weight of each tenure that owes a part, in order of time (FR-12, FR-13).</summary>
    private static List<Part> PartsOf(AllocationLine line, ApartmentFacts apartment, List<AllocationProblem> problems)
    {
        var parts = new List<Part>();
        foreach (var days in CountedDays(line, apartment))
        {
            var percent = PercentPaid(line.Settings, days.IsVacant);
            if (percent == 0)
            {
                continue;
            }

            if (ValueOf(line.Settings.SplitMethod, days) is not { } value)
            {
                AddProblem(ChargeErrors.ValueMissing, days.Days);
                continue;
            }

            if (value == 0)
            {
                continue;
            }

            var owner = days.OwnershipId is { } ownership ? (Id: ownership, Kind: TenureKind.Ownership) : ((long Id, TenureKind Kind)?)null;
            var payer = line.Payer == PayerRole.Resident && days.ResidencyId is { } residency ? (residency, TenureKind.Residency) : owner;
            if (payer is not { } tenure)
            {
                AddProblem(ChargeErrors.NoPayer, days.Days);
                continue;
            }

            var part = parts.Find(p => p.TenureId == tenure.Id);
            if (part is null)
            {
                parts.Add(part = new Part(apartment, tenure.Id, tenure.Kind));
            }

            part.Weight = checked(part.Weight + ((long)(value * ValueScale) * percent * days.Days.Days));
            AddBasis(part.Basis, new ShareBasis(days.Days, value, days.IsVacant));
        }

        return parts;

        // Runs that follow each other are one problem, though something else changed between them.
        void AddProblem(string code, DateRange days)
        {
            if (problems.Count > 0 && problems[^1] is { Days: { } before } last
                && last.Code == code && last.ApartmentId == apartment.ApartmentId && before.End.AddDays(1) == days.Start)
            {
                problems[^1] = last with { Days = new DateRange(before.Start, days.End) };
            }
            else
            {
                problems.Add(new AllocationProblem(code, apartment.ApartmentId, days));
            }
        }
    }

    private static void AddBasis(List<ShareBasis> basis, ShareBasis next)
    {
        if (basis.Count > 0 && basis[^1] is var last
            && (last.Value, last.IsVacant) == (next.Value, next.IsVacant) && last.Days.End.AddDays(1) == next.Days.Start)
        {
            basis[^1] = last with { Days = new DateRange(last.Days.Start, next.Days.End) };
        }
        else
        {
            basis.Add(next);
        }
    }

    /// <summary>The part of a day's weight that is paid, in hundredths of a percent (FR-4). A manual amount is what the
    /// manager decided for the apartment, so it is not reduced.</summary>
    private static int PercentPaid(RuleSettings settings, bool isVacant) =>
        !isVacant || settings.SplitMethod == SplitMethod.ManualList ? FullPercent
        : settings.Vacancy switch
        {
            VacancyTreatment.Full => FullPercent,
            VacancyTreatment.Percentage => (int)(settings.VacancyPercent!.Value * 100),
            _ => 0,
        };

    /// <summary>The value the method splits by; null when it was not recorded. In a vacant apartment without a headcount
    /// nobody lives.</summary>
    private static decimal? ValueOf(SplitMethod method, ApartmentDays days) => method switch
    {
        SplitMethod.Area => days.Area,
        SplitMethod.Ratio => days.Ratio,
        SplitMethod.Residents => days.Headcount ?? (days.IsVacant ? 0 : null),
        _ => 1,
    };

    private static IEnumerable<Money> Shares(AllocationLine line, List<Part> parts) => line.Settings.SplitMethod switch
    {
        // Parts of one apartment follow each other, and so do the groups.
        SplitMethod.Fixed => parts.GroupBy(p => p.Apartment).SelectMany(own => Split(
            LargestRemainder.Part(line.Amount, own.Sum(p => p.Weight), FullWeight(line, own.Key)), own)),
        SplitMethod.ManualList => parts.GroupBy(p => p.Apartment).SelectMany(own => Split(line.ManualAmounts[own.Key.ApartmentId], own)),
        _ => Split(line.Amount, parts),
    };

    private static Money[] Split(Money total, IEnumerable<Part> parts) => LargestRemainder.Split(total, [.. parts.Select(p => p.Weight)]);

    /// <summary>The weight of an apartment that pays the fixed amount in full.</summary>
    private static long FullWeight(AllocationLine line, ApartmentFacts apartment) =>
        (long)ValueScale * FullPercent * CountedDays(line, apartment).Sum(d => d.Days.Days);

    private static TenureShare ToShare(AllocationLine line, Part part, Money share)
    {
        var rounding = LargestRemainder.ToNextMultiple(share, line.Settings.RoundingUnit);
        var buffer = LargestRemainder.Part(share + rounding, (long)(line.Settings.BufferPercent * 100), FullPercent);
        return new TenureShare(
            part.Apartment.ApartmentId, part.TenureId, part.Kind, (decimal)part.Weight / (ValueScale * FullPercent), part.Basis, share, rounding, buffer);
    }

    private sealed class Part(ApartmentFacts apartment, long tenureId, TenureKind kind)
    {
        public ApartmentFacts Apartment { get; } = apartment;

        public long TenureId { get; } = tenureId;

        public TenureKind Kind { get; } = kind;

        public long Weight { get; set; }

        public List<ShareBasis> Basis { get; } = [];
    }
}
