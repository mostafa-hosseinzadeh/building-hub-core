using BuildingHub.Domain.Common;
using BuildingHub.Domain.People;

namespace BuildingHub.Domain.Rules;

/// <summary>
/// One version of a rule (<c>Rules.RuleVersion</c>, R-0006 FR-2 to FR-5), enacted by a decision. It changes only through
/// its <see cref="Rule"/>.
/// </summary>
public sealed class RuleVersion : TrackedEntity, ITenantOwned
{
    public const int TextMaxLength = 2000;

    internal RuleVersion(int number)
    {
        Number = number;
        TextFa = "";
    }

    private RuleVersion()
    {
        TextFa = "";
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public long RuleId { get; private set; }

    /// <summary>1 for the rule's first version, in order of time; statements name the version by it.</summary>
    public int Number { get; private set; }

    /// <summary>The decision that enacted the version (FR-3).</summary>
    public long DecisionId { get; private set; }

    public DateOnly EffectiveFrom { get; private set; }

    /// <summary>The last day in force, inclusive: <see cref="DecidedTo"/>, or the day before the next version when that
    /// is earlier. Null while it runs.</summary>
    public DateOnly? EffectiveTo { get; private set; }

    /// <summary>The last day a decision set, whatever versions follow; null for none.</summary>
    public DateOnly? DecidedTo { get; private set; }

    /// <summary>The decision that ended the rule without a replacement (FR-4), when it was another than the enacting
    /// one.</summary>
    public long? EndDecisionId { get; private set; }

    public string TextFa { get; private set; }

    /// <summary>Optional: the Persian text is shown where it is missing.</summary>
    public string? TextEn { get; private set; }

    /// <summary>Set exactly for the versions of financial rules.</summary>
    public RuleSettings? Settings { get; private set; }

    /// <summary>The last day covered by an issued charge that follows this version; null while none does.</summary>
    public DateOnly? InUseThrough { get; private set; }

    /// <summary>An issued charge follows the version, so its text and settings are fixed (FR-5).</summary>
    public bool IsInUse => InUseThrough is not null;

    /// <summary>The first day the next version may start.</summary>
    public DateOnly NextStartsFrom => (InUseThrough > EffectiveFrom ? InUseThrough.Value : EffectiveFrom).AddDays(1);

    public bool IsInForceOn(DateOnly date) => DatedPeriod.Contains(EffectiveFrom, EffectiveTo, date);

    /// <summary>An issued charge that covers days up to <paramref name="through"/> follows this version: issuing a charge
    /// (R-0008, M3) calls it in its transaction.</summary>
    public void Use(DateOnly through)
    {
        if (!IsInForceOn(through))
        {
            throw new InvalidOperationException("A charge follows the version in force on its days.");
        }

        if (InUseThrough is null || through > InUseThrough)
        {
            InUseThrough = through;
        }
    }

    internal void Apply(RuleVersionInput input)
    {
        if (input.EffectiveTo != DecidedTo)
        {
            // The end is now the enacting decision's.
            (DecidedTo, EndDecisionId) = (input.EffectiveTo, null);
        }

        DecisionId = input.DecisionId;
        EffectiveFrom = input.EffectiveFrom;
        TextFa = input.TextFa!.Trim();
        TextEn = string.IsNullOrWhiteSpace(input.TextEn) ? null : input.TextEn.Trim();
        Settings = input.Settings;
    }

    internal void EndBy(DateOnly lastDay, long decisionId) => (EffectiveTo, DecidedTo, EndDecisionId) = (lastDay, lastDay, decisionId);

    internal void EndBefore(DateOnly? next)
    {
        var last = next?.AddDays(-1);
        EffectiveTo = last is null || DecidedTo < last ? DecidedTo : last;
    }
}
