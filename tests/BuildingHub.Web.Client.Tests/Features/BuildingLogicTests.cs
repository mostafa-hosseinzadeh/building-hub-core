using BuildingHub.Contracts.Building;
using BuildingHub.Web.Client.Features.Building;
using BuildingHub.Web.Client.Formatting;

namespace BuildingHub.Web.Client.Tests.Features;

public sealed class AttributeHistoryTests
{
    [Fact]
    public void A_row_starts_wherever_any_measure_changes_r0001_ac4()
    {
        var start = new DateOnly(2026, 3, 21);
        var change = new DateOnly(2026, 9, 23);
        var rows = AttributeHistory.Rows(
        [
            new(ApartmentMeasure.Area, 120m, start, null),
            new(ApartmentMeasure.ParkingSpaces, 1m, start, change.AddDays(-1)),
            new(ApartmentMeasure.ParkingSpaces, 2m, change, null),
            new(ApartmentMeasure.StorageUnits, 0m, start, null),
            new(ApartmentMeasure.Ratio, 1.5m, start, null),
        ]);

        Assert.Equal(
            [new AttributeRow(start, change.AddDays(-1), 120m, 1.5m, 1m, 0m), new AttributeRow(change, null, 120m, 1.5m, 2m, 0m)],
            rows);
    }
}

public sealed class ApartmentDraftTests
{
    [Fact]
    public void Persian_digits_and_decimal_separator_are_read_as_numbers()
    {
        var draft = new ApartmentDraft { Number = "5", Area = "۱۲۰٫۵", ParkingSpaces = "۱", StorageUnits = "0", Ratio = "۱٫۲۵", EffectiveFrom = new DateOnly(2026, 3, 21) };

        Assert.True(draft.IsValid);
        Assert.Equal(120.5m, draft.ToCreateRequest().Area);
        Assert.Equal(1, draft.ToCreateRequest().ParkingSpaces);
        Assert.Equal(1.25m, draft.ToCreateRequest().Ratio);
    }

    [Theory]
    [InlineData("12a")]
    [InlineData("")]
    public void An_area_that_is_not_a_number_is_not_valid(string area) =>
        Assert.False(new ApartmentDraft { Number = "5", Area = area, EffectiveFrom = new DateOnly(2026, 3, 21) }.IsValid);

    [Fact]
    public void Numbers_are_shown_with_western_digits_and_no_trailing_zeros()
    {
        Assert.Equal("120.5", NumberText.Format(120.50m));
        Assert.Equal("95", NumberText.Format(95.00m));
        Assert.Equal("—", NumberText.Format((int?)null));
    }
}
