using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.Buildings;

/// <summary>
/// An apartment of the building (R-0001 FR-2). Number, floor and note are plain fields; the attributes charge rules
/// use (area, parking spaces, storage units, custom ratio) are dated values, so a past period uses the value valid then (FR-3).
/// </summary>
public sealed class Apartment : TrackedEntity, ITenantOwned
{
    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public const int NumberMaxLength = 20;
    public const int NoteMaxLength = 1000;
    public const int MinFloor = -20;
    public const int MaxFloor = 300;
    public const decimal MaxArea = 100_000m;
    public const int MaxCount = 100;
    public const decimal MaxRatio = 10_000m;

    private readonly List<ApartmentAttributeValue> _attributeValues = [];

    private Apartment()
    {
        Number = "";
    }

    /// <summary>The block the apartment is in; every apartment has one (R-0028 FR-1).</summary>
    public long BlockId { get; private set; }

    /// <summary>Unique within the block. Trimmed, with Western digits and upper-case letters, so "۵a" and "5A" are the same number.</summary>
    public string Number { get; private set; }

    public int? Floor { get; private set; }

    public string? Note { get; private set; }

    public bool IsActive { get; private set; } = true;

    public IReadOnlyCollection<ApartmentAttributeValue> AttributeValues => _attributeValues;

    public static Result<Apartment> Create(
        long blockId, string? number, int? floor, string? note, ApartmentAttributes attributes, DateOnly effectiveFrom)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        var apartment = new Apartment { BlockId = blockId };
        var errors = apartment.ApplyDetails(number, floor, note);
        errors.AddRange(attributes.Validate());
        if (errors.Count > 0)
        {
            return Result.Failure<Apartment>(errors);
        }

        foreach (var (attribute, value) in attributes.Values())
        {
            apartment._attributeValues.Add(new ApartmentAttributeValue(attribute, value, effectiveFrom));
        }

        return apartment;
    }

    public static string NormalizeNumber(string? number) =>
        Calendar.Digits.ToWestern(number?.Trim() ?? "").ToUpperInvariant();

    public IReadOnlyList<DomainError> ChangeDetails(string? number, int? floor, string? note)
    {
        var copy = new Apartment();
        var errors = copy.ApplyDetails(number, floor, note);
        if (errors.Count == 0)
        {
            ApplyDetails(number, floor, note);
        }

        return errors;
    }

    /// <summary>Puts the apartment in a block under a number that is free there (R-0028 FR-5). Its debts and history go
    /// with it.</summary>
    public IReadOnlyList<DomainError> MoveTo(long blockId, string? number)
    {
        var errors = ChangeDetails(number, Floor, Note);
        if (errors.Count == 0)
        {
            BlockId = blockId;
        }

        return errors;
    }

    /// <summary>
    /// Sets the attributes from <paramref name="effectiveFrom"/> on. For each attribute whose value changes, the latest
    /// value ends the day before and a new one starts; on the latest value's own start date the value is corrected in
    /// place. Dates before the latest value are refused, because issued charges may already use that history.
    /// </summary>
    public IReadOnlyList<DomainError> SetAttributes(ApartmentAttributes attributes, DateOnly effectiveFrom)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        var errors = attributes.Validate();
        if (errors.Count > 0)
        {
            return errors;
        }

        var changes = attributes.Values()
            .Select(pair => (pair.Attribute, pair.Value, Latest: Latest(pair.Attribute)))
            .Where(change => change.Latest is null || change.Latest.Value != change.Value)
            .ToList();
        if (changes.Any(change => change.Latest is not null && effectiveFrom < change.Latest.EffectiveFrom))
        {
            return [new DomainError(BuildingErrors.EffectiveDateTooEarly, "effectiveFrom")];
        }

        foreach (var (attribute, value, latest) in changes)
        {
            if (latest is not null && latest.EffectiveFrom == effectiveFrom)
            {
                latest.Correct(value);
                continue;
            }

            latest?.EndOn(effectiveFrom.AddDays(-1));
            _attributeValues.Add(new ApartmentAttributeValue(attribute, value, effectiveFrom));
        }

        return [];
    }

    /// <summary>The value of <paramref name="attribute"/> valid on <paramref name="date"/>, or null before the first one.</summary>
    public decimal? ValueOn(ApartmentMeasure attribute, DateOnly date) =>
        _attributeValues.SingleOrDefault(v => v.Attribute == attribute && v.IsValidOn(date))?.Value;

    public void Deactivate() => IsActive = false;

    public void Activate() => IsActive = true;

    private ApartmentAttributeValue? Latest(ApartmentMeasure attribute) =>
        _attributeValues.Where(v => v.Attribute == attribute).MaxBy(v => v.EffectiveFrom);

    private List<DomainError> ApplyDetails(string? number, int? floor, string? note)
    {
        var errors = new List<DomainError>();
        Number = TextRules.RequiredText(NormalizeNumber(number), NumberMaxLength, "number", errors);
        if (floor is < MinFloor or > MaxFloor)
        {
            errors.Add(new DomainError(BuildingErrors.OutOfRange, "floor"));
        }

        Floor = floor;
        Note = TextRules.OptionalText(note, NoteMaxLength, "note", errors);
        return errors;
    }
}

/// <summary>The dated attributes of an apartment that charge rules use (R-0001 FR-2). Stored in the <c>Attribute</c>
/// column of <see cref="ApartmentAttributeValue"/>.</summary>
public enum ApartmentMeasure
{
    Area,
    ParkingSpaces,
    StorageUnits,
    Ratio,
}

/// <summary>A set of attribute values entered together. Area is in square metres. Area and ratio have at most two
/// decimals; the ratio is what costs split by custom ratio use (R-0008 FR-3).</summary>
public sealed record ApartmentAttributes(decimal Area, int ParkingSpaces, int StorageUnits, decimal Ratio)
{
    public List<DomainError> Validate()
    {
        var errors = new List<DomainError>();
        CheckMeasure(Area, Apartment.MaxArea, "area");
        CheckMeasure(Ratio, Apartment.MaxRatio, "ratio");
        if (ParkingSpaces is < 0 or > Apartment.MaxCount)
        {
            errors.Add(new DomainError(BuildingErrors.OutOfRange, "parkingSpaces"));
        }

        if (StorageUnits is < 0 or > Apartment.MaxCount)
        {
            errors.Add(new DomainError(BuildingErrors.OutOfRange, "storageUnits"));
        }

        return errors;

        void CheckMeasure(decimal value, decimal max, string field)
        {
            if (value <= 0)
            {
                errors.Add(new DomainError(BuildingErrors.MustBePositive, field));
            }
            else if (value > max || decimal.Round(value, 2) != value)
            {
                errors.Add(new DomainError(BuildingErrors.OutOfRange, field));
            }
        }
    }

    public IEnumerable<(ApartmentMeasure Attribute, decimal Value)> Values()
    {
        yield return (ApartmentMeasure.Area, Area);
        yield return (ApartmentMeasure.ParkingSpaces, ParkingSpaces);
        yield return (ApartmentMeasure.StorageUnits, StorageUnits);
        yield return (ApartmentMeasure.Ratio, Ratio);
    }
}

/// <summary>One dated value of an apartment attribute. Values of one attribute never overlap (database exclusion
/// constraint), and <see cref="EffectiveTo"/> is the last day the value applies, inclusive.</summary>
public sealed class ApartmentAttributeValue : TrackedEntity, ITenantOwned
{
    /// <inheritdoc/>
    public long TenantId { get; private set; }

    internal ApartmentAttributeValue(ApartmentMeasure attribute, decimal value, DateOnly effectiveFrom)
    {
        Attribute = attribute;
        Value = value;
        EffectiveFrom = effectiveFrom;
    }

    private ApartmentAttributeValue()
    {
    }

    public long ApartmentId { get; private set; }

    public ApartmentMeasure Attribute { get; private set; }

    public decimal Value { get; private set; }

    public DateOnly EffectiveFrom { get; private set; }

    public DateOnly? EffectiveTo { get; private set; }

    public bool IsValidOn(DateOnly date) => EffectiveFrom <= date && (EffectiveTo is null || date <= EffectiveTo);

    internal void Correct(decimal value) => Value = value;

    internal void EndOn(DateOnly lastDay) => EffectiveTo = lastDay;
}
