using BuildingHub.Domain.Buildings;
using BuildingHub.Domain.Calendar;

namespace BuildingHub.Domain.Tests.Buildings;

public sealed class ApartmentTests
{
    private static readonly DateOnly Start = new(2025, 3, 21);

    private static Apartment Create(decimal area = 80m) =>
        Apartment.Create(1, "5", 2, null, new ApartmentAttributes(area, 1, 1, 1m), Start).Value;

    [Fact]
    public void A_new_apartment_has_every_attribute_from_its_start_date()
    {
        var apartment = Create();

        Assert.True(apartment.IsActive);
        Assert.Equal(80m, apartment.ValueOn(ApartmentMeasure.Area, Start));
        Assert.Equal(1m, apartment.ValueOn(ApartmentMeasure.ParkingSpaces, Start));
        Assert.Equal(1m, apartment.ValueOn(ApartmentMeasure.StorageUnits, Start));
        Assert.Equal(1m, apartment.ValueOn(ApartmentMeasure.Ratio, Start));
        Assert.Null(apartment.ValueOn(ApartmentMeasure.Area, Start.AddDays(-1)));
    }

    [Theory]
    [InlineData(" ۵a ", "5A")]
    [InlineData("12", "12")]
    [InlineData("b-٣", "B-3")]
    public void Numbers_are_normalized(string input, string expected) =>
        Assert.Equal(expected, Apartment.NormalizeNumber(input));

    [Theory]
    [Trait("AC", "R-0001.AC-3")]
    [InlineData(0)]
    [InlineData(-1)]
    public void Area_must_be_positive(decimal area)
    {
        var result = Apartment.Create(1, "5", null, null, new ApartmentAttributes(area, 0, 0, 1m), Start);

        Assert.Contains(result.Errors, e => e.Field == "area" && e.Code == "validation.must_be_positive");
    }

    [Theory]
    [InlineData(80.123, 0, 0, "area")]
    [InlineData(80, -1, 0, "parkingSpaces")]
    [InlineData(80, 0, 101, "storageUnits")]
    public void Attributes_out_of_range_are_refused(decimal area, int parking, int storage, string field)
    {
        var result = Apartment.Create(1, "5", null, null, new ApartmentAttributes(area, parking, storage, 1m), Start);

        Assert.Contains(result.Errors, e => e.Field == field && e.Code == "validation.out_of_range");
    }

    [Theory]
    [InlineData(0, "validation.must_be_positive")]
    [InlineData(-1, "validation.must_be_positive")]
    [InlineData(1.255, "validation.out_of_range")]
    [InlineData(10_000.01, "validation.out_of_range")]
    public void A_ratio_is_positive_with_two_decimals(decimal ratio, string code)
    {
        var result = Apartment.Create(1, "5", null, null, new ApartmentAttributes(80, 0, 0, ratio), Start);

        Assert.Contains(result.Errors, e => e.Field == "ratio" && e.Code == code);
    }

    [Fact]
    public void Number_is_required_and_floor_is_bounded()
    {
        var result = Apartment.Create(1, " ", 999, null, new ApartmentAttributes(80, 0, 0, 1m), Start);

        Assert.Contains(result.Errors, e => e.Field == "number" && e.Code == "validation.required");
        Assert.Contains(result.Errors, e => e.Field == "floor" && e.Code == "validation.out_of_range");
    }

    [Fact]
    [Trait("AC", "R-0001.AC-4")]
    public void A_charge_period_uses_the_area_valid_in_that_period()
    {
        var apartment = Create(80m);
        var mehr1404 = SolarHijriCalendar.ToGregorian(SolarHijriDate.Create(1404, 7, 1));

        Assert.Empty(apartment.SetAttributes(new ApartmentAttributes(95m, 1, 1, 1m), mehr1404));

        var lastOfShahrivar = SolarHijriCalendar.ToGregorian(SolarHijriDate.Create(1404, 6, 31));
        Assert.Equal(80m, apartment.ValueOn(ApartmentMeasure.Area, SolarHijriCalendar.ToGregorian(SolarHijriDate.Create(1404, 6, 1))));
        Assert.Equal(80m, apartment.ValueOn(ApartmentMeasure.Area, lastOfShahrivar));
        Assert.Equal(95m, apartment.ValueOn(ApartmentMeasure.Area, mehr1404));
        Assert.Equal(95m, apartment.ValueOn(ApartmentMeasure.Area, SolarHijriCalendar.ToGregorian(SolarHijriDate.Create(1404, 7, 30))));
        var ended = Assert.Single(apartment.AttributeValues, v => v.Attribute == ApartmentMeasure.Area && v.EffectiveTo is not null);
        Assert.Equal(lastOfShahrivar, ended.EffectiveTo);
    }

    [Fact]
    public void Only_changed_attributes_get_a_new_value()
    {
        var apartment = Create();

        apartment.SetAttributes(new ApartmentAttributes(80m, 2, 1, 1m), Start.AddDays(30));

        Assert.Equal(5, apartment.AttributeValues.Count);
        Assert.Single(apartment.AttributeValues, v => v.Attribute == ApartmentMeasure.Area);
    }

    [Fact]
    public void A_value_on_the_latest_start_date_is_corrected_in_place()
    {
        var apartment = Create();

        apartment.SetAttributes(new ApartmentAttributes(82.5m, 1, 1, 1m), Start);

        Assert.Equal(4, apartment.AttributeValues.Count);
        Assert.Equal(82.5m, apartment.ValueOn(ApartmentMeasure.Area, Start));
    }

    [Fact]
    public void History_before_the_latest_value_is_not_rewritten()
    {
        var apartment = Create();
        apartment.SetAttributes(new ApartmentAttributes(95m, 1, 1, 1m), Start.AddDays(100));

        var errors = apartment.SetAttributes(new ApartmentAttributes(90m, 1, 1, 1m), Start.AddDays(50));

        Assert.Contains(errors, e => e.Field == "effectiveFrom" && e.Code == "building.effective_date_too_early");
        Assert.Equal(80m, apartment.ValueOn(ApartmentMeasure.Area, Start.AddDays(60)));
    }

    [Fact]
    public void Invalid_details_leave_the_apartment_unchanged()
    {
        var apartment = Create();

        var errors = apartment.ChangeDetails("", 3, "note");

        Assert.NotEmpty(errors);
        Assert.Equal(("5", 2, (string?)null), (apartment.Number, apartment.Floor, apartment.Note));
    }
}
