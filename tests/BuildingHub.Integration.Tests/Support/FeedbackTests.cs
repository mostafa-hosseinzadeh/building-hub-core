using System.Net;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Support;
using BuildingHub.Integration.Tests.Access;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static BuildingHub.Integration.Tests.People.PeopleData;

namespace BuildingHub.Integration.Tests.Support;

/// <summary>Feedback from every signed-in user to the administrator (R-0024 FR-5, FR-7, AC-3). Runs on both engines.
/// Synthetic data only.</summary>
public sealed class FeedbackTests(DatabaseFixture database) : IAsyncLifetime
{
    private const string ResidentPassword = "resident-pass-6610-f";

    private AppHost _host = null!;
    private SampleSetup _setup = null!;
    private ApiClient _admin = null!;
    private ApiClient _manager = null!;
    private ApiClient _resident = null!;

    public async ValueTask InitializeAsync()
    {
        _host = await AppHost.StartAsync(database);
        _setup = await SetupData.RunAsync(_host);
        _admin = await StaffAccounts.SignInAsync(_host, "admin", SetupData.AdminPassword);
        _manager = await StaffAccounts.SignInAsync(_host, "manager", SetupData.ManagerPassword);

        var apartment = await ApartmentAsync(_host, "5");
        var resident = await PersonAsync(_manager, "Zahra Sample", "0912 000 0601");
        await _manager.PostOkAsync<Contracts.People.CreateTenureResponse>("buildings/sample-tower/people/tenures", Residency(apartment, Farvardin1403, contactId: resident));
        await AccountForAsync(_host, resident, "09120000601", ResidentPassword);
        _resident = _host.CreateClient();
        await _resident.LoginAsync("09120000601", ResidentPassword);
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        _manager.Dispose();
        _resident.Dispose();
        await _host.DisposeAsync();
    }

    [Fact]
    [Trait("AC", "R-0024.AC-3")]
    public async Task A_resident_sees_their_own_feedback_and_its_reply_and_no_one_elses()
    {
        Assert.Contains(Contracts.Access.Role.Resident, (await _resident.GetOkAsync<Contracts.Access.BuildingSessionResponse>("buildings/sample-tower/access/session")).Roles);
        var managers = await _manager.PostOkAsync<FeedbackItem>("access/feedback", new SendFeedbackRequest(FeedbackKind.Problem, "The save button in settings does nothing.", "/sample-tower/settings"));
        var sent = await _resident.PostOkAsync<FeedbackItem>("access/feedback", new SendFeedbackRequest(FeedbackKind.Idea, "Show the statement in the Bale bot too.", "/sample-tower/my-home"));

        Assert.Equal((FeedbackKind.Idea, "/sample-tower/my-home", null), (sent.Kind, sent.Page, sent.Reply));
        Assert.Equal([sent.Id], (await _resident.GetOkAsync<IReadOnlyList<FeedbackItem>>("access/feedback")).Select(f => f.Id));
        Assert.Equal([managers.Id], (await _manager.GetOkAsync<IReadOnlyList<FeedbackItem>>("access/feedback")).Select(f => f.Id));

        var all = await _admin.GetOkAsync<PagedList<FeedbackAdminItem>>("platform/feedback?answered=false");
        Assert.Equal([sent.Id, managers.Id], all.Items.Select(f => f.Id));
        Assert.Equal(["Sample Holder", "Sample Manager"], all.Items.Select(f => f.Sender));
        Assert.Equal(2, (await _admin.GetOkAsync<SupportSummary>("access/support/summary")).UnansweredFeedback);

        var replied = await _admin.PostOkAsync<FeedbackAdminItem>($"platform/feedback/{sent.Id}/reply", new FeedbackReplyRequest("It is planned for milestone M5. Thank you!"));
        Assert.NotNull(replied.RepliedAt);
        using (var twice = await _admin.PostAsync($"platform/feedback/{sent.Id}/reply", new FeedbackReplyRequest("Again.")))
        {
            await ApiClient.AssertProblemAsync(twice, HttpStatusCode.Conflict, "support.feedback_replied");
        }

        var summary = await _resident.GetOkAsync<SupportSummary>("access/support/summary");
        Assert.Equal((1, (int?)null), (summary.UnreadFeedbackReplies, summary.UnansweredFeedback));
        var mine = Assert.Single(await _resident.GetOkAsync<IReadOnlyList<FeedbackItem>>("access/feedback"));
        Assert.Equal(("It is planned for milestone M5. Thank you!", true), (mine.Reply, mine.ReplyUnread));
        Assert.False(Assert.Single(await _resident.GetOkAsync<IReadOnlyList<FeedbackItem>>("access/feedback")).ReplyUnread);
        Assert.Equal(0, (await _resident.GetOkAsync<SupportSummary>("access/support/summary")).UnreadFeedbackReplies);

        // Nobody but the administrator reads or answers feedback.
        Assert.Equal(HttpStatusCode.Forbidden, (await _resident.GetAsync("platform/feedback")).StatusCode);
        using var answer = await _manager.PostAsync($"platform/feedback/{managers.Id}/reply", new FeedbackReplyRequest("Mine."));
        Assert.Equal(HttpStatusCode.Forbidden, answer.StatusCode);
    }

    [Fact]
    public async Task Feedback_is_checked_filtered_and_audited_without_its_text()
    {
        foreach (var (message, page, field) in new[] { ("", (string?)null, "message"), ("Fine", "https://example.org/", "page"), ("Fine", "//example.org", "page") })
        {
            using var refused = await _resident.PostAsync("access/feedback", new SendFeedbackRequest(FeedbackKind.Praise, message, page));
            Assert.Contains($"\"{field}\"", (await ApiClient.AssertProblemAsync(refused, HttpStatusCode.BadRequest, "validation.invalid_request")).GetRawText(), StringComparison.Ordinal);
        }

        var praise = await _resident.PostOkAsync<FeedbackItem>("access/feedback", new SendFeedbackRequest(FeedbackKind.Praise, "Thank you for the clear statements.", null));
        await _resident.PostOkAsync<FeedbackItem>("access/feedback", new SendFeedbackRequest(FeedbackKind.Idea, "A dark theme, please.", null));

        Assert.Equal([praise.Id], (await _admin.GetOkAsync<PagedList<FeedbackAdminItem>>("platform/feedback?kind=praise")).Items.Select(f => f.Id));
        Assert.Empty((await _admin.GetOkAsync<PagedList<FeedbackAdminItem>>("platform/feedback?answered=true")).Items);
        await ApiClient.AssertProblemAsync(await _admin.GetAsync("platform/feedback?kind=2"), HttpStatusCode.BadRequest, "validation.invalid_request");

        var audit = await _host.WithDbAsync(db => db.AuditEvents.IgnoreQueryFilters().Where(e => e.Action == "support.feedback_sent").Select(e => new { e.TenantId, e.Changes }).ToListAsync());
        Assert.Equal(2, audit.Count);
        Assert.All(audit, e => Assert.Null(e.TenantId));
        Assert.DoesNotContain(audit, e => e.Changes!.Contains("Thank you", StringComparison.Ordinal));
    }
}
