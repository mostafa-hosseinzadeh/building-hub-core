using BuildingHub.Contracts.Rules;

namespace BuildingHub.Web.Client.Features.Rules;

/// <summary>A decision being recorded or corrected (R-0006 FR-1).</summary>
public sealed class DecisionDraft
{
    public DateOnly? Date { get; set; }

    public DecisionSource Source { get; set; }

    public string? Title { get; set; }

    public string? Notes { get; set; }

    public bool IsComplete => Date is not null && !string.IsNullOrWhiteSpace(Title);

    /// <summary>The notes as sent: null when left empty.</summary>
    public string? CleanNotes => string.IsNullOrWhiteSpace(Notes) ? null : Notes.Trim();

    public static DecisionDraft Of(DecisionDetails decision)
    {
        ArgumentNullException.ThrowIfNull(decision);
        return new DecisionDraft { Date = decision.DecisionDate, Source = decision.Source, Title = decision.Title, Notes = decision.Notes };
    }
}
