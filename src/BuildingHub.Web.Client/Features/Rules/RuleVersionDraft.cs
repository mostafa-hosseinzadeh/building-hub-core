using BuildingHub.Contracts.Rules;
using BuildingHub.Web.Client.Formatting;

namespace BuildingHub.Web.Client.Features.Rules;

/// <summary>A rule version being written (R-0006 FR-2). The settings count for financial rules only.</summary>
public sealed class RuleVersionDraft
{
    public const decimal MaxBufferPercent = 10m;

    /// <summary>The units a share may be rounded up to, in rials; the server allows these.</summary>
    public static IReadOnlyList<long> RoundingUnits { get; } = [0, 1_000, 10_000, 100_000];

    public DecisionItem? Decision { get; set; }

    public DateOnly? From { get; set; }

    public DateOnly? To { get; set; }

    public string? TextFa { get; set; }

    public string? TextEn { get; set; }

    public SplitMethod Split { get; set; }

    public VacancyTreatment Vacancy { get; set; }

    public string? VacancyPercent { get; set; }

    public Proration Proration { get; set; }

    public long RoundingUnit { get; set; }

    public string? BufferPercent { get; set; } = "0";

    public bool HasBuffer => NumberText.TryParseDecimal(BufferPercent, out var percent) && percent is >= 0 and <= MaxBufferPercent;

    /// <summary>Nothing and everything are treatments of their own, so the percentage is between them.</summary>
    public bool HasVacancyPercent => Vacancy != VacancyTreatment.Percentage || (NumberText.TryParseDecimal(VacancyPercent, out var percent) && percent is > 0 and < 100);

    /// <summary>A new version starts from the latest one, whose settings mostly stay; its decision and days are new.</summary>
    public static RuleVersionDraft After(RuleVersionItem latest)
    {
        var draft = Of(latest, []);
        (draft.From, draft.To) = (null, null);
        return draft;
    }

    public static RuleVersionDraft Of(RuleVersionItem version, IEnumerable<DecisionItem> decisions)
    {
        ArgumentNullException.ThrowIfNull(version);
        var draft = new RuleVersionDraft
        {
            Decision = decisions.FirstOrDefault(d => d.Id == version.Decision.Id),
            From = version.EffectiveFrom,
            // The end that was decided, not the one the next version gives.
            To = version.DecidedTo,
            TextFa = version.TextFa,
            TextEn = version.TextEn,
        };
        if (version.Settings is { } settings)
        {
            draft.Take(settings);
        }

        return draft;
    }

    /// <summary>Settings without a version, for a charge line of its own (R-0008 FR-5).</summary>
    public static RuleVersionDraft Of(RuleSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var draft = new RuleVersionDraft();
        draft.Take(settings);
        return draft;
    }

    public RuleVersionDraft Copy() => (RuleVersionDraft)MemberwiseClone();

    public bool IsComplete(bool financial) =>
        Decision is not null && From is not null && !string.IsNullOrWhiteSpace(TextFa) && (!financial || (HasBuffer && HasVacancyPercent));

    /// <summary>The request, once <see cref="IsComplete"/>.</summary>
    public SaveRuleVersionRequest ToRequest(bool financial) =>
        new(Decision!.Id, From!.Value, To, TextFa!.Trim(), string.IsNullOrWhiteSpace(TextEn) ? null : TextEn.Trim(), financial ? Settings() : null);

    private void Take(RuleSettings settings) =>
        (Split, Vacancy, VacancyPercent, Proration, RoundingUnit, BufferPercent) = (
            settings.SplitMethod,
            settings.Vacancy,
            settings.VacancyPercent is { } percent ? NumberText.Format(percent) : null,
            settings.Proration,
            settings.RoundingUnit,
            NumberText.Format(settings.BufferPercent));

    /// <summary>The settings, once <see cref="HasBuffer"/> and <see cref="HasVacancyPercent"/>.</summary>
    public RuleSettings Settings()
    {
        _ = NumberText.TryParseDecimal(BufferPercent, out var buffer);
        decimal? vacancy = Vacancy == VacancyTreatment.Percentage && NumberText.TryParseDecimal(VacancyPercent, out var percent) ? percent : null;
        return new RuleSettings(Split, Vacancy, vacancy, Proration, RoundingUnit, buffer);
    }
}
