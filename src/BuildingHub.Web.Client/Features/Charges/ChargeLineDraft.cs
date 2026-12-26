using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Charges;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Contracts.Rules;
using BuildingHub.Contracts.Treasury;
using BuildingHub.Web.Client.Features.Rules;
using BuildingHub.Web.Client.Formatting;

namespace BuildingHub.Web.Client.Features.Charges;

/// <summary>A line of a charge or a recurring charge as the pages show and change it (R-0008 FR-2 to FR-5). It follows a rule
/// or has settings of its own.</summary>
public sealed class ChargeLineDraft
{
    /// <summary>The longest text for the statement, as the server takes it.</summary>
    public const int NoteMaxLength = 200;

    public long? CategoryId { get; set; }

    public string Name { get; private set; } = string.Empty;

    public PayerRole Payer { get; private set; }

    public FundCode Fund { get; private set; }

    public BlockReference? Block { get; set; }

    public bool FollowsRule { get; set; }

    public long? RuleId { get; set; }

    public string? RuleName { get; private set; }

    public int? RuleVersion { get; private set; }

    /// <summary>The settings of the rule version in force in the period, as far as it is known.</summary>
    public RuleSettings? RuleSettings { get; private set; }

    /// <summary>The settings of the line's own, as typed.</summary>
    public RuleVersionDraft Own { get; private set; } = new();

    public long? Amount { get; set; }

    public long? ExpenseId { get; set; }

    public string? Note { get; set; }

    public HashSet<long> Exempt { get; private set; } = [];

    /// <summary>The amounts of a manual list, by apartment.</summary>
    public Dictionary<long, long> Amounts { get; private set; } = [];

    /// <summary>How the line is split; null while its rule has no version in force.</summary>
    public SplitMethod? Split => FollowsRule ? RuleSettings?.SplitMethod ?? (Amounts.Count > 0 ? SplitMethod.ManualList : null) : Own.Split;

    public bool IsList => Split == SplitMethod.ManualList;

    /// <summary>The settings that count, or null while they are not known or not complete.</summary>
    public RuleSettings? Settings => FollowsRule ? RuleSettings : Own is { HasBuffer: true, HasVacancyPercent: true } ? Own.Settings() : null;

    public long Total => IsList ? Amounts.Values.Sum() : Amount ?? 0;

    public bool IsComplete => CategoryId is not null && (FollowsRule ? RuleId is not null : Settings is not null) && (IsList ? Amounts.Count > 0 : Amount > 0);

    public static ChargeLineDraft From(ChargeLineItem line)
    {
        ArgumentNullException.ThrowIfNull(line);
        var draft = new ChargeLineDraft
        {
            CategoryId = line.Category.Id,
            Name = LocalText.Of(line.Category.NameFa, line.Category.NameEn),
            Payer = line.Payer,
            Fund = line.Fund,
            Block = line.Block,
            FollowsRule = line.Rule is not null,
            RuleId = line.Rule?.RuleId,
            RuleName = line.Rule is { } rule ? LocalText.Of(rule.NameFa, rule.NameEn) : null,
            RuleVersion = line.Rule?.VersionNumber,
            RuleSettings = line.Rule is null ? null : line.Settings,
            Amount = line.Amount,
            ExpenseId = line.ExpenseId,
            Note = line.Note,
            Exempt = [.. line.ExemptApartmentIds],
            Amounts = line.ApartmentAmounts.ToDictionary(a => a.ApartmentId, a => a.Amount),
        };
        if (line.Rule is null && line.Settings is { } settings)
        {
            draft.Own = RuleVersionDraft.Of(settings);
        }

        return draft;
    }

    /// <summary>A line that recovers an expense: its category, amount and block, which the manager may change.</summary>
    public static ChargeLineDraft Recovering(ExpenseItem expense, IReadOnlyList<CostCategoryItem> categories)
    {
        ArgumentNullException.ThrowIfNull(expense);
        ArgumentNullException.ThrowIfNull(categories);
        var draft = new ChargeLineDraft { ExpenseId = expense.Id, Amount = expense.Amount, Block = expense.Block };
        if (categories.FirstOrDefault(c => c.Id == expense.Category.Id) is { } category)
        {
            draft.Choose(category);
        }

        return draft;
    }

    /// <summary>A copy to edit, so that cancelling leaves the line as it was.</summary>
    public ChargeLineDraft Copy()
    {
        var copy = (ChargeLineDraft)MemberwiseClone();
        (copy.Own, copy.Exempt, copy.Amounts) = (Own.Copy(), [.. Exempt], new(Amounts));
        return copy;
    }

    /// <summary>Takes a category, whose treatment of vacant apartments is suggested (FR-4).</summary>
    public void Choose(CostCategoryItem category)
    {
        ArgumentNullException.ThrowIfNull(category);
        (CategoryId, Name, Payer, Fund) = (category.Id, LocalText.Of(category.NameFa, category.NameEn), category.Payer, category.Fund);
        (Own.Vacancy, Own.VacancyPercent) = (category.Vacancy, category.VacancyPercent is { } percent ? NumberText.Format(percent) : null);
    }

    /// <summary>Takes a rule with the version in force on a day, or none.</summary>
    public void Follow(RuleItem? rule, DateOnly day)
    {
        var version = rule is null ? null : VersionOn(rule, day);
        (RuleId, RuleName, RuleVersion, RuleSettings) = (rule?.Id, rule is null ? null : LocalText.Of(rule.NameFa, rule.NameEn), version?.Number, version?.Settings);
    }

    /// <summary>The line with the version of its rule in force on a day. A draft names only its rule: which version it follows
    /// is fixed when it is issued.</summary>
    public ChargeLineDraft WithRuleOf(IEnumerable<RuleItem> rules, DateOnly day)
    {
        if (FollowsRule && RuleSettings is null && rules.FirstOrDefault(r => r.Id == RuleId) is { } rule)
        {
            Follow(rule, day);
        }

        return this;
    }

    public static RuleVersionItem? VersionOn(RuleItem rule, DateOnly day)
    {
        ArgumentNullException.ThrowIfNull(rule);
        return rule.Versions.FirstOrDefault(v => v.EffectiveFrom <= day && (v.EffectiveTo is null || v.EffectiveTo >= day));
    }

    /// <summary>The line as the server takes it. Apartments of another block are left out, and so is what the way of splitting
    /// does not use.</summary>
    public SaveChargeLine ToRequest() => new(
        CategoryId!.Value,
        IsList ? null : Amount,
        FollowsRule ? RuleId : null,
        FollowsRule ? null : Own.Settings(),
        Block?.Id,
        ExpenseId,
        IsList ? null : [.. Exempt.Order()],
        IsList ? [.. Amounts.OrderBy(a => a.Key).Select(a => new ApartmentAmount(a.Key, a.Value))] : null,
        string.IsNullOrWhiteSpace(Note) ? null : Note.Trim());

    /// <summary>Keeps only what is said about these apartments: those of the block the line is for.</summary>
    public void KeepOnly(IReadOnlyCollection<long> apartments)
    {
        Exempt.IntersectWith(apartments);
        foreach (var other in Amounts.Keys.Except(apartments).ToList())
        {
            Amounts.Remove(other);
        }
    }
}
