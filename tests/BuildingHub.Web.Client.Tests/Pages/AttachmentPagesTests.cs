using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Billing;
using BuildingHub.Contracts.Files;
using BuildingHub.Contracts.Support;
using BuildingHub.Web.Client.Components;
using BuildingHub.Web.Client.Features.Billing;
using BuildingHub.Web.Client.Features.Support;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;

namespace BuildingHub.Web.Client.Tests.Pages;

/// <summary>The files of tickets, feedback and subscription claims (R-0017 FR-1, R-0024 FR-1, FR-5, R-0026 FR-4).
/// Synthetic data only.</summary>
public sealed class AttachmentPagesTests : FormTestContext
{
    private const string Tickets = "buildings/sample-tower/support/tickets";

    private static readonly DateTimeOffset Now = new(2026, 12, 21, 7, 12, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 21);
    private static readonly FileItem Photo = new(41, "photo.jpg", "image/jpeg", 3);

    private static readonly SubscriptionClaimItem Claim = new(
        5, 1, "sample-tower", "Sample Tower", PeriodKind.Monthly, 24, 100_000, 2_400_000, 2_400_000, Today, "123456789012", null, Today, Now, 27, ClaimState.Submitted, null, null, null, Receipt: Photo);

    private static TicketDetails Ticket(TicketCategory category = TicketCategory.Bug, SubscriptionClaimItem? claim = null) => new(
        new(24, 1, "sample-tower", "Sample Tower", category, "Lift", TicketState.WaitingForAdministrator, Now, Now, null, false),
        "Maryam Sample", null, false, null, null, null, null, [new(1, false, "Maryam Sample", "See the photo.", Now, claim is null ? [Photo] : [])], claim);

    private static void Attach(IRenderedComponent<IComponent> page)
    {
        page.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromBinary([1, 2, 3], "photo.jpg"));
        page.WaitForAssertion(() => Assert.Single(page.FindComponent<FileField>().Instance.Selection.Files));
    }

    [Fact]
    public async Task A_new_ticket_sends_its_files_and_shows_them()
    {
        await SignInAsync(2, Role.Manager);
        Api.Json("POST files", Photo).Json($"POST {Tickets}", Ticket()).Json($"GET {Tickets}/24", Ticket());
        var page = Render<NewTicketPage>();
        await TypeAsync(page, "Subject", "Lift");
        await TypeAreaAsync(page, "Message", "See the photo.");
        Attach(page);
        await ClickAsync(page, "Send");

        Assert.Contains("\"fileIds\":[41]", Api.Posts(Tickets).Single().Body, StringComparison.Ordinal);
        var ticket = Render<TicketPage>(p => p.Add(t => t.Id, 24L));
        ticket.WaitForAssertion(() => Assert.Equal("api/buildinghub/v1/buildings/sample-tower/files/41", ticket.Find("ul.files a").GetAttribute("href")));
    }

    [Fact]
    public async Task Both_sides_answer_with_files_and_the_field_is_empty_again()
    {
        await SignInAsync(2, Role.Manager);
        Api.Json("POST files", Photo).Json($"GET {Tickets}/24", Ticket()).Json($"POST {Tickets}/24/messages", Ticket())
           .Json("GET platform/tickets/24", Ticket()).Json("POST platform/tickets/24/messages", Ticket());
        var page = Render<TicketPage>(p => p.Add(t => t.Id, 24L));
        page.WaitForAssertion(() => Assert.True(HasButton(page, "Send reply")));
        await TypeAreaAsync(page, "Message", "And this one.");
        Attach(page);
        await ClickAsync(page, "Send reply");

        Assert.Contains("\"fileIds\":[41]", Api.Posts($"{Tickets}/24/messages").Single().Body, StringComparison.Ordinal);
        Assert.Empty(page.FindComponent<FileField>().Instance.Selection.Files);

        await SignInAsync(1, Role.Administrator);
        var desk = Render<DeskTicketPage>(p => p.Add(t => t.Id, 24L));
        desk.WaitForAssertion(() => Assert.Equal("api/buildinghub/v1/files/41", desk.Find("ul.files a").GetAttribute("href")));
        await TypeAreaAsync(desk, "Message", "Like this.");
        Attach(desk);
        await ClickAsync(desk, "Send answer");

        Assert.Contains("\"fileIds\":[41]", Api.Posts("platform/tickets/24/messages").Single().Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Feedback_carries_a_screenshot()
    {
        await SignInAsync(4, Role.Resident);
        Api.Json("GET access/feedback", Array.Empty<FeedbackItem>()).Json("POST files", Photo)
           .Json("POST access/feedback", new FeedbackItem(4, FeedbackKind.Idea, "Cut off.", null, Now, null, null, false, Photo));
        var page = Render<FeedbackPage>();
        page.WaitForAssertion(() => Assert.True(HasButton(page, "Send")));
        await TypeAreaAsync(page, "Message", "Cut off.");
        Attach(page);
        await ClickAsync(page, "Send");

        Assert.Contains("\"screenshotFileId\":41", Api.Posts("access/feedback").Single().Body, StringComparison.Ordinal);
        Assert.Contains(page.FindAll("a"), a => a.GetAttribute("href") == "api/buildinghub/v1/files/41");
    }

    [Fact]
    public async Task A_claim_carries_its_receipt_and_the_administrator_sees_it_r0026_fr4()
    {
        await SignInAsync(2, Role.Manager);
        var status = new SubscriptionStatusItem(SubscriptionState.Trial, new(2027, 1, 2), null, new(2027, 1, 2), null, 12);
        Api.Json("GET buildings/sample-tower/billing/subscription", new SubscriptionResponse(
                status, MonthBasis.Jalali, 24, [new(PeriodKind.Monthly, 100_000, 2_400_000, new(2027, 1, 3), new(2027, 2, 2))], [], [], new DepositAccountItem("IR220000000000000000000001", "Sample Operator")))
           .Json("POST files", Photo).Json("POST buildings/sample-tower/billing/claims", Claim);
        var page = Render<SubscriptionPage>();
        page.WaitForAssertion(() => Assert.True(HasButton(page, "Register a payment")));
        await ClickAsync(page, "Register a payment");
        await TypeAsync(page, "Reference", "123456789012");
        Attach(page);
        await ClickAsync(page, "Register a payment");
        Assert.Contains("\"receiptFileId\":41", Api.Posts("buildings/sample-tower/billing/claims").Single().Body, StringComparison.Ordinal);

        await SignInAsync(1, Role.Administrator);
        Api.Json("GET platform/tickets/24", Ticket(TicketCategory.Subscription, Claim));
        var desk = Render<DeskTicketPage>(p => p.Add(t => t.Id, 24L));

        desk.WaitForAssertion(() => Assert.Contains(desk.FindAll("a"), a => a.GetAttribute("href") == "api/buildinghub/v1/files/41"));
    }
}
