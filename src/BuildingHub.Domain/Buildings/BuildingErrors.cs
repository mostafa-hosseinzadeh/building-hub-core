namespace BuildingHub.Domain.Buildings;

public static class BuildingErrors
{
    public const string InvalidTimeZone = "validation.invalid_time_zone";

    /// <summary>The go-live date cannot move after the go-live switch (R-0015).</summary>
    public const string AlreadyLive = "building.already_live";

    /// <summary>Apartment numbers are unique within a block (R-0001 AC-2, R-0028 FR-4).</summary>
    public const string ApartmentNumberTaken = "building.apartment_number_taken";

    /// <summary>Block names are unique in a building; a field error (R-0028 FR-4).</summary>
    public const string BlockNameTaken = "building.block_name_taken";

    /// <summary>The building has several blocks already.</summary>
    public const string AlreadyDivided = "building.already_divided";

    /// <summary>The building has one block, which is not shown or changed before the building is divided (R-0028
    /// FR-2).</summary>
    public const string NotDivided = "building.not_divided";

    /// <summary>A block with an apartment or a record is not removed (R-0028 FR-3).</summary>
    public const string BlockInUse = "building.block_in_use";

    /// <summary>A new attribute value cannot start before the latest one: history is extended, not rewritten.</summary>
    public const string EffectiveDateTooEarly = "building.effective_date_too_early";

    public const string MustBePositive = "validation.must_be_positive";
    public const string OutOfRange = "validation.out_of_range";

    /// <summary>A charge for its block alone was issued to the apartment, so its block is fixed (R-0028 FR-5, AC-5).</summary>
    public const string ApartmentBlockInUse = "building.apartment_block_in_use";
}
