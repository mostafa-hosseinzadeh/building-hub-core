using System.Text.Json.Serialization;

namespace BuildingHub.Contracts.Building;

/// <summary>A dated apartment attribute (R-0001 FR-3).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ApartmentMeasure>))]
public enum ApartmentMeasure
{
    Area,
    ParkingSpaces,
    StorageUnits,
    Ratio,
}

/// <summary>An apartment with the attribute values valid on the requested date; a value is null when the apartment had
/// none yet. <c>Block</c> is null while the building has one block.</summary>
public sealed record ApartmentSummary(
    long Id,
    string Number,
    int? Floor,
    string? Note,
    bool IsActive,
    decimal? Area,
    int? ParkingSpaces,
    int? StorageUnits,
    decimal? Ratio,
    BlockReference? Block = null)
{
    /// <summary>The number as pages show it: "A-1" in a building with several blocks, otherwise the number.</summary>
    public string Label => ApartmentLabel.Of(Block?.Name, Number);
}

public sealed record ApartmentAttributeHistoryItem(ApartmentMeasure Measure, decimal Value, DateOnly EffectiveFrom, DateOnly? EffectiveTo);

public sealed record ApartmentDetails(ApartmentSummary Apartment, IReadOnlyList<ApartmentAttributeHistoryItem> History);

/// <summary>Creates an apartment whose attributes apply from <c>EffectiveFrom</c> (R-0001 FR-2). <c>BlockId</c> is needed when the
/// building has several blocks; without it the apartment goes into the only one (R-0028 FR-1).</summary>
public sealed record CreateApartmentRequest(
    string Number,
    int? Floor,
    string? Note,
    decimal Area,
    int ParkingSpaces,
    int StorageUnits,
    decimal Ratio,
    DateOnly EffectiveFrom,
    long? BlockId = null);

/// <summary>Moves an apartment to a block, under a number that is free there (R-0028 FR-5).</summary>
public sealed record MoveApartmentRequest(long BlockId, string Number);

/// <summary>Changes the plain fields of an apartment.</summary>
public sealed record UpdateApartmentRequest(string Number, int? Floor, string? Note);

/// <summary>New attribute values from <c>EffectiveFrom</c> on; unchanged values keep their history (R-0001 FR-3).</summary>
public sealed record SetApartmentAttributesRequest(decimal Area, int ParkingSpaces, int StorageUnits, decimal Ratio, DateOnly EffectiveFrom);

/// <summary>The building settings the administrator edits. The fiscal-year start changes with the ledger (R-0007 FR-5).
/// Without <c>WarnMissingAttachments</c> or <c>ChargeDueDays</c> that setting stays as it is.</summary>
public sealed record UpdateBuildingSettingsRequest(
    string Name,
    string? Address,
    string? TimeZone,
    DateOnly GoLiveDate,
    CurrencyUnit DefaultCurrencyUnit,
    DigitStyle DefaultDigits,
    bool? WarnMissingAttachments = null,
    int? ChargeDueDays = null);
