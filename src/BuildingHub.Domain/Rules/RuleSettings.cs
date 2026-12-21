using BuildingHub.Domain.Common;
using BuildingHub.Domain.People;

namespace BuildingHub.Domain.Rules;

/// <summary>How a cost is split among apartments (R-0008 FR-3).</summary>
public enum SplitMethod
{
    Equal,
    Area,
    Residents,
    Ratio,
    Fixed,
    ManualList,
}

/// <summary>What a vacant apartment pays of its share (R-0008 FR-4).</summary>
public enum VacancyTreatment
{
    Full,
    Percentage,
    None,
}

/// <summary>Who pays when residents change within a period (R-0008 FR-5).</summary>
public enum Proration
{
    DayBased,
    PeriodEnd,
}

/// <summary>The structured settings of a financial rule version (R-0006 FR-2), which the charges of M3 follow.
/// <paramref name="VacancyPercent"/> is set exactly for <see cref="VacancyTreatment.Percentage"/>;
/// <paramref name="RoundingUnit"/> is in rials, 0 for none; <paramref name="BufferPercent"/> goes to the shortfall
/// coverage reserve.</summary>
public sealed record RuleSettings(
    SplitMethod SplitMethod,
    VacancyTreatment Vacancy,
    decimal? VacancyPercent,
    Proration Proration,
    long RoundingUnit,
    decimal BufferPercent)
{
    public const decimal MaxBufferPercent = 10m;

    /// <summary>The units a share may be rounded up to, in rials; 0 keeps whole rials.</summary>
    public static IReadOnlyList<long> RoundingUnits { get; } = [0, 1_000, 10_000, 100_000];

    /// <summary>Adds an error for each value out of its range, on fields under <c>settings</c>.</summary>
    internal void Validate(List<DomainError> errors)
    {
        Check(Enum.IsDefined(SplitMethod), TextRules.InvalidFormat, "splitMethod");
        Check(Enum.IsDefined(Vacancy), TextRules.InvalidFormat, "vacancy");
        Check(Enum.IsDefined(Proration), TextRules.InvalidFormat, "proration");
        Check(RoundingUnits.Contains(RoundingUnit), PeopleErrors.OutOfRange, "roundingUnit");
        Check(BufferPercent is >= 0 and <= MaxBufferPercent && HasTwoDecimals(BufferPercent), PeopleErrors.OutOfRange, "bufferPercent");
        if (Vacancy != VacancyTreatment.Percentage)
        {
            Check(VacancyPercent is null, PeopleErrors.NotApplicable, "vacancyPercent");
        }
        else if (VacancyPercent is not { } percent)
        {
            Check(false, PeopleErrors.Required, "vacancyPercent");
        }
        else
        {
            // Nothing and everything are treatments of their own.
            Check(percent is > 0 and < 100 && HasTwoDecimals(percent), PeopleErrors.OutOfRange, "vacancyPercent");
        }

        void Check(bool valid, string code, string field)
        {
            if (!valid)
            {
                errors.Add(new DomainError(code, $"settings.{field}"));
            }
        }
    }

    private static bool HasTwoDecimals(decimal value) => decimal.Round(value, 2) == value;
}
