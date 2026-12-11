namespace BuildingHub.Application.Statements;

/// <summary>
/// A statement ready to draw: every text is already localized and formatted (digits, separators, dates),
/// so the renderer only lays it out (R-0014, ADR 0008).
/// </summary>
public sealed record StatementDocument(
    bool RightToLeft,
    string BuildingName,
    string Title,
    string Subtitle,
    IReadOnlyList<StatementColumn> Columns,
    IReadOnlyList<IReadOnlyList<string>> Rows,
    IReadOnlyList<string> TotalRow,
    string Footer);

/// <summary>A table column. <paramref name="Width"/> is relative to the other columns.</summary>
public sealed record StatementColumn(string Header, float Width, bool IsAmount);
