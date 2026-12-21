using BuildingHub.Domain.Common;
using BuildingHub.Domain.People;

namespace BuildingHub.Domain.Rules;

/// <summary>Who took a decision.</summary>
public enum DecisionSource
{
    BuildingMeeting,
    Manager,
}

/// <summary>
/// What the building meeting or the manager decided (<c>Rules.Decision</c>, R-0006 FR-1). Every rule version names the
/// decision that enacted it (FR-3). It may be corrected until an issued charge follows one of its versions, which the
/// caller checks; files may be added at any time (<see cref="DecisionFile"/>).
/// </summary>
public sealed class Decision : TrackedEntity, ITenantOwned
{
    public const int TitleMaxLength = 200;
    public const int NotesMaxLength = 4000;

    private Decision()
    {
        Title = "";
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public DateOnly DecisionDate { get; private set; }

    public DecisionSource Source { get; private set; }

    public string Title { get; private set; }

    public string? Notes { get; private set; }

    public static Result<Decision> Record(DateOnly date, DecisionSource source, string? title, string? notes, DateOnly today)
    {
        var decision = new Decision();
        var errors = decision.Change(date, source, title, notes, today);
        return errors.Count == 0 ? decision : Result.Failure<Decision>(errors);
    }

    /// <summary>Corrects the decision. A decision was taken by <paramref name="today"/>, the building's date. Nothing
    /// changes when there are errors.</summary>
    public IReadOnlyList<DomainError> Change(DateOnly date, DecisionSource source, string? title, string? notes, DateOnly today)
    {
        var errors = new List<DomainError>();
        if (date > today)
        {
            errors.Add(new DomainError(PeopleErrors.OutOfRange, "decisionDate"));
        }

        if (!Enum.IsDefined(source))
        {
            errors.Add(new DomainError(TextRules.InvalidFormat, "source"));
        }

        var cleanTitle = TextRules.RequiredText(title, TitleMaxLength, "title", errors);
        var cleanNotes = TextRules.OptionalText(notes, NotesMaxLength, "notes", errors);
        if (errors.Count == 0)
        {
            (DecisionDate, Source, Title, Notes) = (date, source, cleanTitle, cleanNotes);
        }

        return errors;
    }
}

/// <summary>A file of a decision (<c>Rules.DecisionFile</c>, R-0006 FR-1): minutes or a signature sheet. It is the
/// file's owner; the manager, the auditor and the administrator read it, not every member, because it holds
/// neighbours' names and signatures. Files are added and never removed (R-0017 FR-5).</summary>
public sealed class DecisionFile : TrackedEntity, ITenantOwned
{
    public const int MaxPerDecision = 20;

    private DecisionFile()
    {
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public long DecisionId { get; private set; }

    public long FileId { get; private set; }

    public static DecisionFile Of(long decisionId, long fileId) => new() { DecisionId = decisionId, FileId = fileId };
}
