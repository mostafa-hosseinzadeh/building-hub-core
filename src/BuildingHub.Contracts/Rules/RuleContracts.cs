using System.Text.Json.Serialization;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Files;

namespace BuildingHub.Contracts.Rules;

[JsonConverter(typeof(JsonStringEnumConverter<DecisionSource>))]
public enum DecisionSource
{
    BuildingMeeting,
    Manager,
}

[JsonConverter(typeof(JsonStringEnumConverter<RuleCategory>))]
public enum RuleCategory
{
    Financial,
    NonFinancial,
}

[JsonConverter(typeof(JsonStringEnumConverter<SplitMethod>))]
public enum SplitMethod
{
    Equal,
    Area,
    Residents,
    Ratio,
    Fixed,
    ManualList,
}

[JsonConverter(typeof(JsonStringEnumConverter<VacancyTreatment>))]
public enum VacancyTreatment
{
    Full,
    Percentage,
    None,
}

[JsonConverter(typeof(JsonStringEnumConverter<Proration>))]
public enum Proration
{
    DayBased,
    PeriodEnd,
}

/// <summary>Where a rule version stands on the building's date.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<RuleVersionState>))]
public enum RuleVersionState
{
    Upcoming,
    InForce,
    Ended,
}

/// <summary>A decision in the list. <c>RuleCount</c> counts the rules it enacted or ended.</summary>
public sealed record DecisionItem(long Id, DateOnly DecisionDate, DecisionSource Source, string Title, int FileCount, int RuleCount);

/// <summary>A rule version of a decision. <c>Ended</c> is true when the decision ended the rule with this version, and
/// false when it enacted the version.</summary>
public sealed record DecisionRule(long RuleId, string NameFa, string? NameEn, long VersionId, int Number, bool Ended);

/// <summary>A decision with its files. While <c>IsInUse</c> an issued charge follows one of its rule versions: only
/// files may be added.</summary>
public sealed record DecisionDetails(
    long Id,
    DateOnly DecisionDate,
    DecisionSource Source,
    string Title,
    string? Notes,
    string? RecordedBy,
    DateTimeOffset RecordedAt,
    bool IsInUse,
    IReadOnlyList<FileItem> Files,
    IReadOnlyList<DecisionRule> Rules);

/// <summary>A new decision. <c>FileIds</c> are the user's uploads (<c>POST files</c>), up to 20 for a decision.</summary>
public sealed record RecordDecisionRequest(DateOnly DecisionDate, DecisionSource Source, string Title, string? Notes, IReadOnlyList<long>? FileIds = null);

public sealed record UpdateDecisionRequest(DateOnly DecisionDate, DecisionSource Source, string Title, string? Notes);

public sealed record AddDecisionFilesRequest(IReadOnlyList<long> FileIds);

/// <summary>The settings of a financial rule version. <c>VacancyPercent</c> (over 0 and under 100) is given exactly
/// with <c>Percentage</c>. <c>RoundingUnit</c> is 0, 1,000, 10,000 or 100,000 rials; <c>BufferPercent</c> 0 to 10. The
/// percentages have up to two decimals.</summary>
public sealed record RuleSettings(
    SplitMethod SplitMethod, VacancyTreatment Vacancy, decimal? VacancyPercent, Proration Proration, long RoundingUnit, decimal BufferPercent);

/// <summary>A decision as every member sees it: who took it and when.</summary>
public sealed record DecisionReference(DecisionSource Source, DateOnly DecisionDate);

/// <summary>A decision as the manager's rules page names it.</summary>
public sealed record RuleDecision(long Id, DateOnly DecisionDate, DecisionSource Source, string Title);

/// <summary>A version. <c>EffectiveTo</c> is the last day in force: its own decided end (<c>DecidedTo</c>) or the day
/// before the next version. <c>InUseThrough</c> is the last day of the issued charges that follow it; while it is set
/// the version does not change, and the next one starts after it.</summary>
public sealed record RuleVersionItem(
    long Id,
    int Number,
    RuleVersionState State,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    DateOnly? DecidedTo,
    string TextFa,
    string? TextEn,
    RuleSettings? Settings,
    RuleDecision Decision,
    RuleDecision? EndDecision,
    DateOnly? InUseThrough);

/// <summary>A rule with its versions, the latest first. <c>Block</c> is null for the whole building.</summary>
public sealed record RuleItem(
    long Id, string NameFa, string? NameEn, RuleCategory Category, IReadOnlyList<RuleVersionItem> Versions, BlockReference? Block = null);

/// <summary>A version to add or the new content of one. The days are inclusive; <c>EffectiveTo</c> null leaves the end
/// open. <c>TextEn</c> is optional; <c>Settings</c> are for financial rules, which need them.</summary>
public sealed record SaveRuleVersionRequest(
    long DecisionId, DateOnly EffectiveFrom, DateOnly? EffectiveTo, string TextFa, string? TextEn, RuleSettings? Settings);

/// <summary>A new rule with its first version. <c>BlockId</c> is the block it is for, or null for the whole building; it
/// does not change later (R-0028 FR-6).</summary>
public sealed record AddRuleRequest(string NameFa, string? NameEn, RuleCategory Category, SaveRuleVersionRequest Version, long? BlockId = null);

/// <summary>Ends a rule without a replacement after <c>LastDay</c>.</summary>
public sealed record EndRuleRequest(DateOnly LastDay, long DecisionId);

/// <summary>A version as every member sees it.</summary>
public sealed record MemberRuleVersion(
    int Number, DateOnly EffectiveFrom, DateOnly? EffectiveTo, string TextFa, string? TextEn, DecisionReference Decision);

/// <summary>A rule as every member sees it: the version in force, the next one when it is known, and the earlier ones,
/// the latest first. Texts and names without English are shown in Persian. <c>Block</c> is null for the whole building;
/// members see the rules of every block (R-0028 FR-10).</summary>
public sealed record MemberRule(
    long Id, string NameFa, string? NameEn, RuleCategory Category, MemberRuleVersion? Current, MemberRuleVersion? Next, IReadOnlyList<MemberRuleVersion> Earlier,
    BlockReference? Block = null);

/// <summary>The rules on <c>Date</c>, the building's today. <c>NoLongerInForce</c> are rules that were in force
/// before.</summary>
public sealed record RulesInForceResponse(DateOnly Date, IReadOnlyList<MemberRule> InForce, IReadOnlyList<MemberRule> NoLongerInForce);
