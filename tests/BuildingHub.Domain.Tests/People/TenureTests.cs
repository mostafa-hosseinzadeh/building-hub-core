using BuildingHub.Domain.Calendar;
using BuildingHub.Domain.People;

namespace BuildingHub.Domain.Tests.People;

public sealed class TenureTests
{
    private static readonly DateOnly Farvardin1403 = SolarHijriCalendar.ToGregorian(SolarHijriDate.Create(1403, 1, 1));
    private static readonly DateOnly LastOf1403 = SolarHijriCalendar.ToGregorian(SolarHijriDate.Create(1403, 12, 29));
    private static readonly DateOnly Farvardin1404 = SolarHijriCalendar.ToGregorian(SolarHijriDate.Create(1404, 1, 1));

    [Fact]
    public void The_dates_the_integration_tests_use_are_the_official_ones()
    {
        Assert.Equal(new DateOnly(2024, 3, 20), Farvardin1403);
        Assert.Equal(new DateOnly(2025, 3, 19), LastOf1403);
        Assert.Equal(new DateOnly(2025, 3, 21), Farvardin1404);
    }

    [Fact]
    [Trait("AC", "R-0002.AC-1")]
    public void Co_owner_shares_must_total_100()
    {
        var result = Tenure.CreateOwnership(1, Farvardin1403, null, [new(10, 50m), new(11, 40m)]);

        var error = Assert.Single(result.Errors);
        Assert.Equal("people.coowner_shares_not_100", error.Code);
        Assert.Null(error.Field);
    }

    [Fact]
    public void Shares_with_two_decimals_that_total_100_are_accepted()
    {
        var tenure = Tenure.CreateOwnership(1, Farvardin1403, null, [new(10, 33.33m), new(11, 33.33m), new(12, 33.34m)]).Value;

        Assert.Equal(3, tenure.CoOwners.Count);
        Assert.Equal(12, tenure.MainOwnerId());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(100.5)]
    [InlineData(33.333)]
    public void A_share_outside_0_to_100_or_with_three_decimals_is_a_field_error(decimal share)
    {
        var result = Tenure.CreateOwnership(1, Farvardin1403, null, [new(10, share), new(11, 100m - share)]);

        Assert.Contains(result.Errors, e => e.Field == "coOwners[0].sharePercent" && e.Code == "validation.out_of_range");
        Assert.DoesNotContain(result.Errors, e => e.Code == "people.coowner_shares_not_100");
    }

    [Fact]
    public void An_ownership_needs_co_owners_and_takes_no_contact()
    {
        var empty = Tenure.CreateOwnership(1, Farvardin1403, null, []);
        Assert.Contains(empty.Errors, e => e.Field == "coOwners" && e.Code == "validation.required");

        var duplicate = Tenure.CreateOwnership(1, Farvardin1403, null, [new(10, 50m), new(10, 50m)]);
        Assert.Contains(duplicate.Errors, e => e.Field == "coOwners" && e.Code == "validation.duplicate");

        var ownership = Tenure.CreateOwnership(1, Farvardin1403, null, [new(10, 100m)]).Value;
        var errors = ownership.Change(Farvardin1403, null, 10, [new(10, 100m)]);
        Assert.Contains(errors, e => e.Field == "contactPersonId" && e.Code == "validation.not_applicable");
    }

    [Fact]
    public void A_residency_takes_no_co_owners_and_may_have_no_contact()
    {
        var residency = Tenure.CreateResidency(1, Farvardin1403, null, null).Value;

        Assert.Null(residency.ContactPersonId);
        var errors = residency.Change(Farvardin1403, null, null, [new(10, 100m)]);
        Assert.Contains(errors, e => e.Field == "coOwners" && e.Code == "validation.not_applicable");
    }

    [Fact]
    public void The_end_cannot_be_before_the_start()
    {
        var residency = Tenure.CreateResidency(1, Farvardin1404, null, null).Value;

        var errors = residency.End(LastOf1403);

        Assert.Contains(errors, e => e.Field == "toDate" && e.Code == "validation.end_before_start");
        Assert.Null(residency.ToDate);
    }

    [Fact]
    [Trait("AC", "R-0002.AC-2")]
    public void Tenures_of_one_kind_overlap_until_the_first_ends_before_the_second_starts()
    {
        var first = Tenure.CreateResidency(5, Farvardin1403, null, null).Value;
        var second = Tenure.CreateResidency(5, Farvardin1404, null, null).Value;
        var ownership = Tenure.CreateOwnership(5, Farvardin1404, null, [new(10, 100m)]).Value;

        Assert.True(first.Overlaps(second));
        Assert.False(first.Overlaps(ownership));

        Assert.Empty(first.End(LastOf1403));
        Assert.False(first.Overlaps(second));
        Assert.True(first.IsActiveOn(LastOf1403));
        Assert.False(first.IsActiveOn(Farvardin1404));
    }

    [Fact]
    public void Changing_co_owners_keeps_those_who_stay()
    {
        var tenure = Tenure.CreateOwnership(1, Farvardin1403, null, [new(10, 50m), new(11, 50m)]).Value;
        var kept = tenure.CoOwners.Single(c => c.PersonId == 10);

        Assert.Empty(tenure.Change(Farvardin1403, null, null, [new(10, 60m), new(12, 40m)]));

        Assert.Same(kept, tenure.CoOwners.Single(c => c.PersonId == 10));
        Assert.Equal(60m, kept.SharePercent);
        Assert.Equal([10L, 12L], tenure.CoOwners.Select(c => c.PersonId).Order());
    }
}
