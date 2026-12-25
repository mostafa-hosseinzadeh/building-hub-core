namespace BuildingHub.Domain.Rules;

public static class RuleErrors
{
    /// <summary>An issued charge follows the version, so it no longer changes (R-0006 FR-5, AC-1).</summary>
    public const string VersionInUse = "rules.version_in_use";

    /// <summary>An issued charge follows a rule version of the decision, which then only takes files (R-0006 FR-1).</summary>
    public const string DecisionInUse = "rules.decision_in_use";

    /// <summary>A version starts after the one before it, and after the days that issued charges already follow that
    /// one; a field error.</summary>
    public const string StartTooEarly = "rules.start_too_early";

    /// <summary>Issued charges follow the version after the wanted last day; a field error.</summary>
    public const string EndTooEarly = "rules.end_too_early";

    /// <summary>A draft or a recurring charge follows the rule, so its only version stays.</summary>
    public const string RuleInUse = "rules.rule_in_use";
}
