using BuildingHub.Contracts.Building;
using BuildingHub.Web.Client.Formatting;
using BuildingHub.Web.Client.Resources;
using Microsoft.Extensions.Localization;

namespace BuildingHub.Web.Client.Features.Building;

/// <summary>
/// An apartment's fields as typed. Numbers stay text until saved, so a half-typed value is kept and reported instead of
/// lost (FE-16); the server checks ranges (R-0001 FR-2).
/// </summary>
public sealed class ApartmentDraft
{
    /// <summary>The block of a new apartment, in a building with several (R-0028 FR-1).</summary>
    public long? BlockId { get; set; }

    public string? Number { get; set; }

    public string? Floor { get; set; }

    public string? Note { get; set; }

    public string? Area { get; set; }

    public string? ParkingSpaces { get; set; } = "0";

    public string? StorageUnits { get; set; } = "0";

    /// <summary>For costs split by custom ratio (R-0008 FR-3); 1 for every apartment until the manager changes it.</summary>
    public string? Ratio { get; set; } = "1";

    public DateOnly? EffectiveFrom { get; set; }

    public bool IsValid =>
        !string.IsNullOrWhiteSpace(Number) && FloorValid && EffectiveFrom is not null && MeasuresValid;

    public bool MeasuresValid =>
        NumberText.TryParseDecimal(Area, out _) && NumberText.TryParseInt(ParkingSpaces, out _) && NumberText.TryParseInt(StorageUnits, out _)
        && NumberText.TryParseDecimal(Ratio, out _);

    private bool FloorValid => string.IsNullOrWhiteSpace(Floor) || NumberText.TryParseInt(Floor, out _);

    public static ApartmentDraft From(ApartmentSummary apartment)
    {
        ArgumentNullException.ThrowIfNull(apartment);
        return new()
        {
            Number = apartment.Number,
            Floor = apartment.Floor is { } floor ? NumberText.Format(floor) : null,
            Note = apartment.Note,
            Area = apartment.Area is { } area ? NumberText.Format(area) : null,
            ParkingSpaces = NumberText.Format(apartment.ParkingSpaces ?? 0),
            StorageUnits = NumberText.Format(apartment.StorageUnits ?? 0),
            Ratio = NumberText.Format(apartment.Ratio ?? 1),
        };
    }

    /// <summary>"Not a number" under a filled field that does not parse.</summary>
    public static string? NumberError(string? text, bool whole, IStringLocalizer<Strings> l)
    {
        ArgumentNullException.ThrowIfNull(l);
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var valid = whole ? NumberText.TryParseInt(text, out _) : NumberText.TryParseDecimal(text, out _);
        return valid ? null : l[whole ? "NotAWholeNumber" : "NotANumber"].Value;
    }

    public string? FloorError(IStringLocalizer<Strings> l) => NumberError(Floor, whole: true, l);

    public CreateApartmentRequest ToCreateRequest() => new(
        Number!.Trim(), ParseFloor(), Blank(Note), ParseDecimal(Area), ParseInt(ParkingSpaces), ParseInt(StorageUnits), ParseDecimal(Ratio), EffectiveFrom!.Value, BlockId);

    public UpdateApartmentRequest ToUpdateRequest() => new(Number!.Trim(), ParseFloor(), Blank(Note));

    public SetApartmentAttributesRequest ToAttributesRequest() =>
        new(ParseDecimal(Area), ParseInt(ParkingSpaces), ParseInt(StorageUnits), ParseDecimal(Ratio), EffectiveFrom!.Value);

    private int? ParseFloor() => NumberText.TryParseInt(Floor, out var floor) ? floor : null;

    private static decimal ParseDecimal(string? text) => NumberText.TryParseDecimal(text, out var value) ? value : 0;

    private static int ParseInt(string? text) => NumberText.TryParseInt(text, out var value) ? value : 0;

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
