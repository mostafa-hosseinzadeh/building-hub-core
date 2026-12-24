using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.Charges;

/// <summary>Lines that are the same every period, issued by the manager with one action per period (R-0008 FR-10;
/// <c>Charges.RecurringCharge</c>). Nothing is issued by a timer. A change affects later charges only.</summary>
public sealed class RecurringCharge : TrackedEntity, ITenantOwned
{
    public const int NameMaxLength = 100;

    private readonly List<ChargeLine> _lines = [];

    private RecurringCharge()
    {
        Name = "";
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public string Name { get; private set; }

    /// <summary>False while the manager stopped it.</summary>
    public bool IsActive { get; private set; } = true;

    public IReadOnlyCollection<ChargeLine> Lines => _lines;

    public static Result<RecurringCharge> Create(string? name, IReadOnlyList<ChargeLine> lines)
    {
        var charge = new RecurringCharge();
        var errors = charge.Change(name, lines);
        return errors.Count == 0 ? charge : Result.Failure<RecurringCharge>(errors);
    }

    /// <summary>Changes the name and replaces the lines; nothing changes when there are errors.</summary>
    public IReadOnlyList<DomainError> Change(string? name, IReadOnlyList<ChargeLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var errors = new List<DomainError>();
        var cleaned = TextRules.RequiredText(name, NameMaxLength, "name", errors);
        if (lines.Count == 0)
        {
            errors.Add(new DomainError(TextRules.Required, "lines"));
        }

        if (errors.Count == 0)
        {
            Name = cleaned;
            _lines.Clear();
            _lines.AddRange(lines);
        }

        return errors;
    }

    public void SetActive(bool isActive) => IsActive = isActive;
}
