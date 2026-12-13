namespace BuildingHub.Domain.Buildings;

public static class BuildingErrors
{
    public const string AlreadyExists = "building.already_exists";
    public const string InvalidTimeZone = "validation.invalid_time_zone";

    /// <summary>The go-live date cannot move after the go-live switch (R-0015).</summary>
    public const string AlreadyLive = "building.already_live";

    /// <summary>Apartment numbers are unique (R-0001 AC-2).</summary>
    public const string ApartmentNumberTaken = "building.apartment_number_taken";

    /// <summary>A new attribute value cannot start before the latest one: history is extended, not rewritten.</summary>
    public const string EffectiveDateTooEarly = "building.effective_date_too_early";

    public const string MustBePositive = "validation.must_be_positive";
    public const string OutOfRange = "validation.out_of_range";
}
