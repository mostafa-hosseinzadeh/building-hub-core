using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.Buildings;

/// <summary>A block of the building (R-0028, ADR 0023): a label on apartments, rules and journal lines, not a set of
/// books of its own. Every building has at least one. The first has no name until the building is divided, and while
/// it is the only one, blocks are never shown.</summary>
public sealed class Block : TrackedEntity, ITenantOwned
{
    /// <summary>Short, because the name comes before the apartment number.</summary>
    public const int NameMaxLength = 20;

    private Block()
    {
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    /// <summary>Unique in the building, letter case ignored; trimmed, with Western digits. Null only for the block a
    /// building starts with.</summary>
    public string? Name { get; private set; }

    /// <summary>The place in every list; ties go by id.</summary>
    public int SortOrder { get; private set; }

    /// <summary>The block a new building starts with.</summary>
    public static Block CreateFirst() => new();

    /// <summary>A further block; <paramref name="field"/> names the input its errors belong to.</summary>
    public static Result<Block> Create(string? name, int sortOrder, string field = "name")
    {
        var block = new Block { SortOrder = sortOrder };
        var errors = block.Rename(name, field);
        return errors.Count == 0 ? block : Result.Failure<Block>(errors);
    }

    /// <summary>Changes the name, also on earlier records. Nothing changes when there are errors.</summary>
    public IReadOnlyList<DomainError> Rename(string? name, string field = "name")
    {
        var errors = new List<DomainError>();
        var normalized = TextRules.RequiredText(Calendar.Digits.ToWestern(name ?? ""), NameMaxLength, field, errors);
        if (errors.Count == 0)
        {
            Name = normalized;
        }

        return errors;
    }

    public void PlaceAt(int sortOrder) => SortOrder = sortOrder;

    /// <summary>Whether the two would be the same name to a reader.</summary>
    public bool HasSameName(Block other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return string.Equals(Name, other.Name, StringComparison.OrdinalIgnoreCase);
    }
}
