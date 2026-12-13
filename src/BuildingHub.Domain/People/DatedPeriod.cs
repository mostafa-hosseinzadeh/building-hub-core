using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.People;

/// <summary>Rules for periods with an inclusive start and an optional inclusive end (null: still running). The same
/// rule is enforced in the database with exclusion constraints on <c>daterange(from, to, '[]')</c>.</summary>
public static class DatedPeriod
{
    public static bool Overlaps(DateOnly from, DateOnly? to, DateOnly otherFrom, DateOnly? otherTo) =>
        (otherTo is null || from <= otherTo) && (to is null || otherFrom <= to);

    public static bool Contains(DateOnly from, DateOnly? to, DateOnly date) => from <= date && (to is null || date <= to);

    /// <summary>Adds <see cref="PeopleErrors.EndBeforeStart"/> for the end field when it is before the start.</summary>
    public static void Validate(DateOnly from, DateOnly? to, string toField, List<DomainError> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (to < from)
        {
            errors.Add(new DomainError(PeopleErrors.EndBeforeStart, toField));
        }
    }
}
