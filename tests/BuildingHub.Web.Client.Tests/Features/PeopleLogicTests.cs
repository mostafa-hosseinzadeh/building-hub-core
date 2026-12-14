using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.People;
using BuildingHub.Web.Client.Features.People;
using BuildingHub.Web.Client.Session;

namespace BuildingHub.Web.Client.Tests.Features;

public sealed class TenureDraftTests
{
    [Fact]
    public void Ownership_shares_must_total_100_r0002_ac1()
    {
        var draft = TenureDraft.New(TenureKind.Ownership, new DateOnly(2026, 3, 21));
        draft.CoOwners[0].PersonId = 1;
        draft.CoOwners[0].Share = "60";
        draft.CoOwners.Add(new CoOwnerDraft { PersonId = 2, Share = "۳۰" });

        Assert.Equal(90, draft.ShareTotal);
        Assert.False(draft.IsValid);

        draft.CoOwners[1].Share = "40";
        Assert.True(draft.IsValid);
        Assert.Equal([new CoOwnerShare(1, 60), new CoOwnerShare(2, 40)], draft.ToCreateRequest(7).CoOwners);
    }

    [Fact]
    public void A_residency_needs_no_contact_and_sends_no_owners()
    {
        var draft = TenureDraft.New(TenureKind.Residency, new DateOnly(2026, 3, 21));

        Assert.True(draft.IsValid);
        var request = draft.ToCreateRequest(7);
        Assert.Null(request.ContactPersonId);
        Assert.Null(request.CoOwners);
        Assert.False(request.OwnerOccupied);
    }
}

public sealed class TimelineTests : IDisposable
{
    public TimelineTests() => DisplayOptions.Current = DisplayOptions.Default;

    [Fact]
    public void The_range_covers_whole_jalali_years_from_the_first_start_to_today()
    {
        // 1404/01/01 is 2025-03-21; 1405/12/29 is 2027-03-20.
        var timeline = Timeline.Covering([new DateOnly(2025, 6, 1)], [], new DateOnly(2026, 12, 13));

        Assert.Equal(new DateOnly(2025, 3, 21), timeline.From);
        Assert.Equal(new DateOnly(2027, 3, 20), timeline.To);
        Assert.Equal(["1404", "1405"], timeline.Years().Select(y => y.Label));
    }

    [Fact]
    public void Gregorian_users_get_gregorian_years()
    {
        DisplayOptions.Current = DisplayOptions.Default with { Calendar = CalendarSystem.Gregorian };

        var timeline = Timeline.Year(new DateOnly(2026, 12, 13));

        Assert.Equal(new DateOnly(2026, 1, 1), timeline.From);
        Assert.Equal(new DateOnly(2026, 12, 31), timeline.To);
    }

    [Fact]
    public void Bars_are_placed_in_percent_and_an_open_end_runs_to_the_end()
    {
        DisplayOptions.Current = DisplayOptions.Default with { Calendar = CalendarSystem.Gregorian };
        var timeline = Timeline.Year(new DateOnly(2025, 6, 1)); // 365 days

        var bar = timeline.Bar(new DateOnly(2025, 1, 1), new DateOnly(2025, 1, 1).AddDays(72), "a", "a");
        var open = timeline.Bar(new DateOnly(2025, 7, 2), null, "b", "b");

        Assert.Equal(0, bar!.Start);
        Assert.Equal(20, bar.Width);
        Assert.False(bar.Open);
        Assert.True(open!.Open);
        Assert.Equal(100, Math.Round(open.Start + open.Width, 3));
        Assert.Null(timeline.Bar(new DateOnly(2024, 1, 1), new DateOnly(2024, 12, 31), "c", "c"));
    }

    public void Dispose() => DisplayOptions.Current = DisplayOptions.Default;
}
