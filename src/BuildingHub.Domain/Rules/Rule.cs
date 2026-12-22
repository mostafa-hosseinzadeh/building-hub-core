using BuildingHub.Domain.Common;
using BuildingHub.Domain.People;

namespace BuildingHub.Domain.Rules;

/// <summary>Financial rules carry <see cref="RuleSettings"/>; the others are text only, such as quiet hours.</summary>
public enum RuleCategory
{
    Financial,
    NonFinancial,
}

/// <summary>What the manager enters for a rule version (R-0006 FR-2). <paramref name="EffectiveTo"/> is the last day,
/// inclusive; null while no end is decided.</summary>
public sealed record RuleVersionInput(
    long DecisionId, DateOnly EffectiveFrom, DateOnly? EffectiveTo, string? TextFa, string? TextEn, RuleSettings? Settings);

/// <summary>
/// A building rule (<c>Rules.Rule</c>, R-0006 FR-2) and its versions in order of time. Versions never overlap (FR-4):
/// each one ends at its own decided end or on the day before the next one starts, whichever comes first, so adding,
/// moving or removing a version moves the end of the one before it (AC-3). A database constraint guarantees it.
/// </summary>
/// <remarks>Load the rule with its versions. A change that moves a version's start later, or removes a version, lets the
/// one before it run longer; the database would see an overlap if it wrote that first, so such changes leave the
/// earlier end in place until <see cref="CloseGaps"/>, which the caller saves separately.</remarks>
public sealed class Rule : TrackedEntity, ITenantOwned
{
    public const int NameMaxLength = 100;

    private readonly List<RuleVersion> _versions = [];

    private Rule()
    {
        NameFa = "";
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public string NameFa { get; private set; }

    /// <summary>Optional: the Persian name is shown where it is missing.</summary>
    public string? NameEn { get; private set; }

    public RuleCategory Category { get; private set; }

    /// <summary>The block the rule is for, or null for the whole building (R-0028 FR-6). Chosen once, because charges
    /// for that block follow the rule.</summary>
    public long? BlockId { get; private set; }

    /// <summary>The highest version number. Adding and removing versions change this row, so two such changes at the same
    /// moment end in a concurrency conflict.</summary>
    public int LastVersionNumber { get; private set; }

    public IReadOnlyCollection<RuleVersion> Versions => _versions;

    /// <summary>A rule with its first version.</summary>
    public static Result<Rule> Create(string? nameFa, string? nameEn, RuleCategory category, RuleVersionInput first, long? blockId = null)
    {
        ArgumentNullException.ThrowIfNull(first);
        var errors = new List<DomainError>();
        var rule = new Rule
        {
            NameFa = TextRules.RequiredText(nameFa, NameMaxLength, "nameFa", errors),
            NameEn = TextRules.OptionalText(nameEn, NameMaxLength, "nameEn", errors),
            Category = category,
            BlockId = blockId,
        };
        if (!Enum.IsDefined(category))
        {
            errors.Add(new DomainError(TextRules.InvalidFormat, "category"));
            return Result.Failure<Rule>(errors);
        }

        var version = rule.AddVersion(first);
        errors.AddRange(version.Errors.Select(e => e.Under("version")));
        return errors.Count == 0 ? rule : Result.Failure<Rule>(errors);
    }

    /// <summary>Adds a version after the latest one, which then ends on the day before it at the latest (AC-3).</summary>
    public Result<RuleVersion> AddVersion(RuleVersionInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var latest = Ordered().LastOrDefault();
        var errors = Validate(input, latest, null);
        if (errors.Count > 0)
        {
            return Result.Failure<RuleVersion>(errors);
        }

        var version = new RuleVersion(++LastVersionNumber);
        version.Apply(input);
        version.EndBefore(null);
        latest?.EndBefore(version.EffectiveFrom);
        _versions.Add(version);
        return version;
    }

    /// <summary>Changes a version that no issued charge follows (FR-5, AC-1). It stays between its neighbours. Save, then
    /// call <see cref="CloseGaps"/>. Nothing changes when there are errors.</summary>
    public IReadOnlyList<DomainError> ChangeVersion(RuleVersion version, RuleVersionInput input)
    {
        ArgumentNullException.ThrowIfNull(version);
        ArgumentNullException.ThrowIfNull(input);
        if (version.IsInUse)
        {
            return [new DomainError(RuleErrors.VersionInUse)];
        }

        var (previous, next) = Neighbours(version);
        var errors = Validate(input, previous, next);
        if (errors.Count > 0)
        {
            return errors;
        }

        version.Apply(input);
        version.EndBefore(next?.EffectiveFrom);
        if (previous?.EffectiveTo >= version.EffectiveFrom)
        {
            previous.EndBefore(version.EffectiveFrom);
        }

        return [];
    }

    /// <summary>Removes a version that no issued charge follows. Save, then call <see cref="CloseGaps"/>: the one before
    /// it runs on. A rule without versions left is the caller's to delete.</summary>
    public IReadOnlyList<DomainError> RemoveVersion(RuleVersion version)
    {
        ArgumentNullException.ThrowIfNull(version);
        if (version.IsInUse)
        {
            return [new DomainError(RuleErrors.VersionInUse)];
        }

        _versions.Remove(version);
        LastVersionNumber = _versions.Select(v => v.Number).DefaultIfEmpty(0).Max();
        return [];
    }

    /// <summary>Ends the rule without a replacement (FR-4): the latest version's last day in force and the decision that
    /// ended it. It may end sooner than decided before, never later: that needs a new version.</summary>
    public IReadOnlyList<DomainError> End(DateOnly lastDay, long decisionId)
    {
        var latest = Ordered().Last();
        var error = lastDay < latest.EffectiveFrom ? PeopleErrors.EndBeforeStart
            : lastDay < latest.InUseThrough ? RuleErrors.EndTooEarly
            : lastDay > latest.EffectiveTo ? PeopleErrors.OutOfRange
            : null;
        if (error is not null)
        {
            return [new DomainError(error, "lastDay")];
        }

        latest.EndBy(lastDay, decisionId);
        return [];
    }

    /// <summary>Lets every version run to its own decided end or to the day before the next one.</summary>
    public void CloseGaps()
    {
        var ordered = Ordered();
        for (var i = 0; i < ordered.Count; i++)
        {
            ordered[i].EndBefore(i + 1 < ordered.Count ? ordered[i + 1].EffectiveFrom : null);
        }
    }

    private List<RuleVersion> Ordered() => [.. _versions.OrderBy(v => v.EffectiveFrom)];

    private (RuleVersion? Previous, RuleVersion? Next) Neighbours(RuleVersion version)
    {
        var ordered = Ordered();
        var index = ordered.IndexOf(version);
        return (index > 0 ? ordered[index - 1] : null, index + 1 < ordered.Count ? ordered[index + 1] : null);
    }

    private List<DomainError> Validate(RuleVersionInput input, RuleVersion? previous, RuleVersion? next)
    {
        var errors = new List<DomainError>();
        if (previous is not null && input.EffectiveFrom < previous.NextStartsFrom)
        {
            errors.Add(new DomainError(RuleErrors.StartTooEarly, "effectiveFrom"));
        }
        else if (input.EffectiveFrom >= next?.EffectiveFrom)
        {
            errors.Add(new DomainError(PeopleErrors.OutOfRange, "effectiveFrom"));
        }

        DatedPeriod.Validate(input.EffectiveFrom, input.EffectiveTo, "effectiveTo", errors);
        TextRules.RequiredText(input.TextFa, RuleVersion.TextMaxLength, "textFa", errors);
        TextRules.OptionalText(input.TextEn, RuleVersion.TextMaxLength, "textEn", errors);
        if (Category == RuleCategory.Financial)
        {
            if (input.Settings is null)
            {
                errors.Add(new DomainError(PeopleErrors.Required, "settings"));
            }

            input.Settings?.Validate(errors);
        }
        else if (input.Settings is not null)
        {
            errors.Add(new DomainError(PeopleErrors.NotApplicable, "settings"));
        }

        return errors;
    }
}
