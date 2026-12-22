using System.Net;
using BuildingHub.Contracts.Billing;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Files;
using BuildingHub.Contracts.Support;
using BuildingHub.Contracts.Tenancy;
using BuildingHub.Domain.Files;
using BuildingHub.Integration.Tests.Access;
using BuildingHub.Integration.Tests.Infrastructure;
using BuildingHub.Tests.Shared;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;
using static BuildingHub.Integration.Tests.People.PeopleData;

namespace BuildingHub.Integration.Tests.Files;

/// <summary>Uploads, the records that take them, and who may read them (R-0017), through ticket attachments, the
/// feedback screenshot (R-0024 FR-1, FR-5) and the receipt of a subscription claim (R-0026 FR-4). Runs on both engines.
/// Synthetic data only.</summary>
public sealed class FileTests(DatabaseFixture database) : IAsyncLifetime
{
    private const string Building = "buildings/sample-tower";
    private const string Tickets = Building + "/support/tickets";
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
        await _manager.PostOkAsync<Contracts.People.CreateTenureResponse>(Building + "/people/tenures", Residency(apartment, Farvardin1403, contactId: resident));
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
    [Trait("AC", "R-0017.AC-1")]
    public async Task Only_real_images_and_pdfs_up_to_5_MB_are_read()
    {
        using (var html = await _manager.UploadAsync("<html><script>alert(1)</script></html>"u8.ToArray(), "receipt.jpg"))
        {
            await ApiClient.AssertProblemAsync(html, HttpStatusCode.UnsupportedMediaType, "files.type_not_allowed");
        }

        using (var damaged = await _manager.UploadAsync([0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3], "receipt.jpg"))
        {
            await ApiClient.AssertProblemAsync(damaged, HttpStatusCode.BadRequest, "files.image_unreadable");
        }

        using (var large = await _manager.UploadAsync([.. SampleImages.Pdf(), .. new byte[StoredFile.MaxSize]], "large.pdf"))
        {
            await ApiClient.AssertProblemAsync(large, HttpStatusCode.RequestEntityTooLarge, "files.too_large");
        }

        using (var empty = await _manager.UploadAsync([], "empty.pdf"))
        {
            await ApiClient.AssertProblemAsync(empty, HttpStatusCode.BadRequest, "validation.invalid_request");
        }

        // A form that ends early, as after a lost connection, and one without a boundary.
        foreach (var (body, type) in new[]
        {
            ("--b\r\nContent-Disposition: form-data; name=\"file\"; filename=\"a.pdf\"\r\n\r\n%PDF-", "multipart/form-data; boundary=b"),
            ("garbage", "multipart/form-data; boundary=b"),
            ("garbage", "multipart/form-data"),
        })
        {
            using var form = new StringContent(body);
            form.Headers.ContentType = System.Net.Http.Headers.MediaTypeHeaderValue.Parse(type);
            using var broken = await _manager.UploadFormAsync(form);
            await ApiClient.AssertProblemAsync(broken, HttpStatusCode.BadRequest, "validation.invalid_request");
        }

        using (var json = await _manager.PostAsync("files", new { file = "x" }))
        {
            await ApiClient.AssertProblemAsync(json, HttpStatusCode.UnsupportedMediaType, "http.unsupported_media_type");
        }

        using (var forged = await _manager.UploadAsync(SampleImages.Pdf(), "a.pdf", withAntiforgery: false))
        {
            await ApiClient.AssertProblemAsync(forged, HttpStatusCode.BadRequest, "access.antiforgery_failed");
        }

        using (var anonymous = _host.CreateClient())
        using (var refused = await anonymous.UploadAsync(SampleImages.Pdf(), "a.pdf"))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        }

        Assert.Equal(0, await _host.WithDbAsync(db => db.StoredFiles.IgnoreQueryFilters().CountAsync()));
        Assert.Empty(StoredKeys());
    }

    [Fact]
    [Trait("AC", "R-0017.AC-2")]
    public async Task A_phone_photo_comes_back_without_its_location()
    {
        var photo = SampleImages.PhotoWithLocation(orientation: 6);
        Assert.True(photo.AsSpan().IndexOf("Exif"u8) > 0);

        var file = await _manager.UploadOkAsync(photo, "IMG_0001.JPEG");

        Assert.Equal(("IMG_0001.jpg", "image/jpeg"), (file.Name, file.ContentType));
        using var response = await _manager.GetAsync($"files/{file.Id}");
        Assert.Equal("image/jpeg", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("inline", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.True(response.Headers.CacheControl?.NoStore);
        var stored = await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        Assert.Equal(file.Size, stored.Length);
        Assert.Equal(-1, stored.AsSpan().IndexOf("Exif"u8));
        using var bitmap = SKBitmap.Decode(stored);
        Assert.Equal((32, 64), (bitmap.Width, bitmap.Height));
    }

    [Fact]
    [Trait("AC", "R-0017.AC-3")]
    public async Task A_ticket_attachment_is_read_only_by_those_who_read_the_ticket()
    {
        var pdf = SampleImages.Pdf("lift contract");
        var contract = await _manager.UploadOkAsync(pdf, "قرارداد آسانسور.pdf");
        var photo = await _manager.UploadOkAsync(SampleImages.Encode(SKEncodedImageFormat.Webp), "lift.webp");

        // Until a record takes it, an upload is its uploader's alone.
        Assert.Equal(HttpStatusCode.OK, (await _manager.GetAsync($"files/{contract.Id}")).StatusCode);
        await AssertNotFoundAsync(_admin, $"files/{contract.Id}");
        await AssertNotFoundAsync(_resident, $"files/{contract.Id}");
        await AssertNotFoundAsync(_manager, $"{Building}/files/{contract.Id}");

        var ticket = await _manager.PostOkAsync<TicketDetails>(Tickets, new OpenTicketRequest(TicketCategory.Bug, "Lift", "See the contract.", null, null, [contract.Id, photo.Id, photo.Id]));

        Assert.Equal([contract, photo], Assert.Single(ticket.Messages).Attachments);
        using (var download = await _manager.GetAsync($"{Building}/files/{contract.Id}"))
        {
            Assert.Equal(pdf, await download.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
            Assert.Equal("application/pdf", download.Content.Headers.ContentType?.MediaType);
            Assert.Equal("attachment", download.Content.Headers.ContentDisposition?.DispositionType);
            Assert.Equal("قرارداد آسانسور.pdf", download.Content.Headers.ContentDisposition?.FileNameStar);
        }

        Assert.Equal(HttpStatusCode.OK, (await _admin.GetAsync($"files/{contract.Id}")).StatusCode);
        Assert.Equal([contract, photo], (await _admin.GetOkAsync<TicketDetails>($"platform/tickets/{ticket.Ticket.Id}")).Messages[0].Attachments);

        // The same answer as for a file that does not exist, in the building and outside it.
        await AssertNotFoundAsync(_resident, $"{Building}/files/{contract.Id}");
        await AssertNotFoundAsync(_resident, $"files/{contract.Id}");
        await AssertNotFoundAsync(_resident, $"{Building}/files/999999");
        var other = await SetupData.CreateAccountAsync(_host, new Contracts.Building.NewAccount("other", "Other Manager", StaffAccounts.NextPhone(), null, StaffAccounts.Password));
        await SetupData.CreateBuildingAsync(_host, other, SetupData.Building(route: "other-tower", name: "Other Tower"));
        using var otherManager = await StaffAccounts.SignInAsync(_host, "other", StaffAccounts.Password);
        await AssertNotFoundAsync(otherManager, $"buildings/other-tower/files/{contract.Id}");

        // The administrator's answer carries files too, which the manager reads in the building.
        var answer = await _admin.UploadOkAsync(SampleImages.Pdf("answer"), "answer.pdf");
        await _admin.PostOkAsync<TicketDetails>($"platform/tickets/{ticket.Ticket.Id}/messages", new TicketMessageRequest("Attached.", [answer.Id]));
        Assert.Equal([answer], (await _manager.GetOkAsync<TicketDetails>($"{Tickets}/{ticket.Ticket.Id}")).Messages[1].Attachments);
        Assert.Equal(HttpStatusCode.OK, (await _manager.GetAsync($"{Building}/files/{answer.Id}")).StatusCode);

        // They count as the building's storage, and the audit names them.
        var building = await _admin.GetOkAsync<PlatformBuildingDetails>($"platform/buildings/{_setup.BuildingId}");
        Assert.Equal(contract.Size + photo.Size + answer.Size, building.Building.StorageBytes);
        var opened = await _host.WithDbAsync(db => db.AuditEvents.Where(e => e.Action == "support.ticket_opened").Select(e => e.Changes).SingleAsync());
        Assert.Contains($"{contract.Id}", opened, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_message_takes_up_to_five_unused_files_of_its_author()
    {
        var files = new List<FileItem>();
        for (var i = 0; i < 6; i++)
        {
            files.Add(await _manager.UploadOkAsync(SampleImages.Pdf($"{i}"), $"{i}.pdf"));
        }

        var foreign = await _resident.UploadOkAsync(SampleImages.Pdf("theirs"), "theirs.pdf");
        await AssertFieldAsync(_manager, new OpenTicketRequest(TicketCategory.Bug, "Six", "Six files.", null, null, [.. files.Select(f => f.Id)]), "files.too_many");
        await AssertFieldAsync(_manager, new OpenTicketRequest(TicketCategory.Bug, "Theirs", "Not mine.", null, null, [foreign.Id]), "validation.unknown_reference");

        // A refused ticket leaves the files free for the corrected one; a used file is not taken twice.
        var ticket = await _manager.PostOkAsync<TicketDetails>(Tickets, new OpenTicketRequest(TicketCategory.Bug, "Five", "Five files.", null, null, [.. files.Take(5).Select(f => f.Id)]));
        Assert.Equal(5, ticket.Messages[0].Attachments.Count);
        await AssertFieldAsync(_manager, new OpenTicketRequest(TicketCategory.Bug, "Again", "Used.", null, null, [files[0].Id]), "validation.unknown_reference");

        // Files need a message.
        using var bare = await _manager.PostAsync($"{Tickets}/{ticket.Ticket.Id}/messages", new TicketMessageRequest(" ", [files[5].Id]));
        Assert.Contains("validation.required", (await ApiClient.AssertProblemAsync(bare, HttpStatusCode.BadRequest, "validation.invalid_request")).GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "R-0017.AC-4")]
    public async Task A_building_takes_files_up_to_512_KB_unless_the_administrator_sets_another_limit()
    {
        static byte[] PdfOf(int size) => [.. SampleImages.Pdf(), .. new byte[size - SampleImages.Pdf().Length]];
        OpenTicketRequest With(FileItem file) => new(TicketCategory.Bug, "Scan", "Attached.", null, null, [file.Id]);
        var limit = $"platform/buildings/{_setup.BuildingId}/file-limit";
        Assert.Equal(FileLimits.DefaultMaxSize, (await _manager.GetOkAsync<Contracts.Access.BuildingSessionResponse>($"{Building}/access/session")).MaxFileSize);
        await _manager.PostOkAsync<TicketDetails>(Tickets, With(await _manager.UploadOkAsync(PdfOf(StoredFile.DefaultMaxSize), "fits.pdf")));
        var scan = await _manager.UploadOkAsync(PdfOf(StoredFile.DefaultMaxSize + 1), "scan.pdf");
        await AssertFieldAsync(_manager, With(scan), "files.too_large");

        foreach (var outside in new[] { 99, 5121 })
        {
            using var refused = await _admin.PostAsync(limit, new FileLimitRequest(outside));
            await ApiClient.AssertProblemAsync(refused, HttpStatusCode.BadRequest, "validation.invalid_request");
        }

        using (var manager = await _manager.PostAsync(limit, new FileLimitRequest(5120)))
        {
            Assert.Equal(HttpStatusCode.Forbidden, manager.StatusCode);
        }

        Assert.Equal(1024, (await _admin.PostOkAsync<PlatformBuildingDetails>(limit, new FileLimitRequest(1024))).MaxFileKilobytes);
        var ticket = await _manager.PostOkAsync<TicketDetails>(Tickets, With(scan));
        Assert.Equal(1024 * 1024, ticket.MaxFileSize);
        Assert.Equal(1024 * 1024, (await _manager.GetOkAsync<Contracts.Access.BuildingSessionResponse>($"{Building}/access/session")).MaxFileSize);

        // The building's limit also holds for the administrator's answer; a file taken before stays.
        await _admin.PostOkAsync<PlatformBuildingDetails>(limit, new FileLimitRequest(100));
        var answer = await _admin.UploadOkAsync(PdfOf(100 * 1024 + 1), "answer.pdf");
        using (var refused = await _admin.PostAsync($"platform/tickets/{ticket.Ticket.Id}/messages", new TicketMessageRequest("Attached.", [answer.Id])))
        {
            Assert.Contains("files.too_large", (await ApiClient.AssertProblemAsync(refused, HttpStatusCode.BadRequest, "validation.invalid_request")).GetRawText(), StringComparison.Ordinal);
        }

        Assert.Equal(HttpStatusCode.OK, (await _manager.GetAsync($"{Building}/files/{scan.Id}")).StatusCode);
        Assert.Null((await _admin.PostOkAsync<PlatformBuildingDetails>(limit, new FileLimitRequest(null))).MaxFileKilobytes);
        Assert.Equal(3, await _host.WithDbAsync(db => db.AuditEvents.IgnoreQueryFilters().CountAsync(e => e.Action == "tenancy.building_file_limit_changed" && e.TenantId == _setup.BuildingId)));
        await Assert.ThrowsAnyAsync<System.Data.Common.DbException>(() => _host.WithDbAsync(db =>
            db.Database.ExecuteSqlInterpolatedAsync($"""UPDATE "Tenancy"."Tenant" SET "MaxFileKilobytes" = 99 WHERE "Id" = {_setup.BuildingId}""")));
    }

    [Fact]
    public async Task Feedback_carries_one_screenshot_seen_by_its_sender_and_the_administrator()
    {
        var pdf = await _resident.UploadOkAsync(SampleImages.Pdf(), "page.pdf");
        using (var refused = await _resident.PostAsync("access/feedback", new SendFeedbackRequest(FeedbackKind.Problem, "Cut dates.", null, pdf.Id)))
        {
            Assert.Contains("files.type_not_allowed", (await ApiClient.AssertProblemAsync(refused, HttpStatusCode.BadRequest, "validation.invalid_request")).GetRawText(), StringComparison.Ordinal);
        }

        var screenshot = await _resident.UploadOkAsync(SampleImages.Encode(SKEncodedImageFormat.Png), "screen.png");
        var sent = await _resident.PostOkAsync<FeedbackItem>("access/feedback", new SendFeedbackRequest(FeedbackKind.Problem, "Cut dates.", null, screenshot.Id));

        Assert.Equal(screenshot, sent.Screenshot);
        Assert.Equal(screenshot, Assert.Single(await _resident.GetOkAsync<IReadOnlyList<FeedbackItem>>("access/feedback")).Screenshot);
        Assert.Equal(screenshot, Assert.Single((await _admin.GetOkAsync<PagedList<FeedbackAdminItem>>("platform/feedback")).Items).Screenshot);
        Assert.Equal(screenshot, (await _admin.PostOkAsync<FeedbackAdminItem>($"platform/feedback/{sent.Id}/reply", new FeedbackReplyRequest("Thank you."))).Screenshot);
        Assert.Equal(HttpStatusCode.OK, (await _resident.GetAsync($"files/{screenshot.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _admin.GetAsync($"files/{screenshot.Id}")).StatusCode);
        await AssertNotFoundAsync(_manager, $"files/{screenshot.Id}");
        await AssertNotFoundAsync(_manager, $"{Building}/files/{screenshot.Id}");
    }

    [Fact]
    public async Task A_subscription_claim_carries_its_receipt_which_the_database_keeps()
    {
        await _admin.PostOkAsync<BillingSettingsResponse>("platform/billing/settings", new UpdateBillingSettingsRequest(true, 30, 7, null, null, null));
        await _admin.PostOkAsync<BillingSettingsResponse>("platform/billing/prices", new SetSubscriptionPriceRequest(PeriodKind.Monthly, 100_000, true));
        var receipt = await _manager.UploadOkAsync(SampleImages.Encode(SKEncodedImageFormat.Jpeg), "receipt.jpg");
        var today = Application.Access.UserRoles.PlatformDate(_host.Clock.GetUtcNow());

        var claim = await _manager.PostOkAsync<SubscriptionClaimItem>($"{Building}/billing/claims", new RegisterSubscriptionClaimRequest(PeriodKind.Monthly, 100_000, today, "Ref-0100", null, receipt.Id));

        Assert.Equal(receipt, claim.Receipt);
        Assert.Equal(receipt, Assert.Single((await _manager.GetOkAsync<SubscriptionResponse>($"{Building}/billing/subscription")).Claims).Receipt);
        Assert.Equal(receipt, Assert.Single((await _admin.GetOkAsync<PagedList<SubscriptionClaimItem>>("platform/billing/claims")).Items).Receipt);
        Assert.Equal(receipt, (await _admin.GetOkAsync<TicketDetails>($"platform/tickets/{claim.TicketId}")).SubscriptionClaim?.Receipt);
        Assert.Equal(HttpStatusCode.OK, (await _manager.GetAsync($"{Building}/files/{receipt.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _admin.GetAsync($"files/{receipt.Id}")).StatusCode);
        await AssertNotFoundAsync(_resident, $"{Building}/files/{receipt.Id}");

        // FR-5: a file of a financial record cannot be deleted, not even past the application.
        await Assert.ThrowsAnyAsync<System.Data.Common.DbException>(() => _host.WithDbAsync(db =>
            db.Database.ExecuteSqlInterpolatedAsync($"""DELETE FROM "Files"."StoredFile" WHERE "Id" = {receipt.Id}""")));
    }

    [Fact]
    public async Task Uploads_no_record_took_are_limited_and_deleted_after_a_day()
    {
        var used = await _manager.UploadOkAsync(SampleImages.Pdf("used"), "used.pdf");
        await _manager.PostOkAsync<TicketDetails>(Tickets, new OpenTicketRequest(TicketCategory.Bug, "Used", "Used.", null, null, [used.Id]));
        FileItem unused = null!;
        for (var i = 0; i < StoredFile.MaxUnusedPerUser; i++)
        {
            unused = await _manager.UploadOkAsync(SampleImages.Pdf($"{i}"), $"{i}.pdf");
        }

        using (var refused = await _manager.UploadAsync(SampleImages.Pdf(), "more.pdf"))
        {
            await ApiClient.AssertProblemAsync(refused, HttpStatusCode.Conflict, "files.too_many_unused");
        }

        await _admin.PostOkAsync<Contracts.System.JobRunItem>("system/jobs/UnusedFilesCleanup/run", null);
        Assert.Equal(StoredFile.MaxUnusedPerUser + 1, StoredKeys().Count);

        _host.Clock.Advance(StoredFile.UnusedKeptFor + TimeSpan.FromMinutes(1));
        using var admin = await StaffAccounts.SignInAsync(_host, "admin", SetupData.AdminPassword);
        await admin.PostOkAsync<Contracts.System.JobRunItem>("system/jobs/UnusedFilesCleanup/run", null);

        var left = await _host.WithDbAsync(db => db.StoredFiles.IgnoreQueryFilters().Select(f => new { f.Id, f.StorageKey }).SingleAsync());
        Assert.Equal(used.Id, left.Id);
        Assert.Equal([left.StorageKey], StoredKeys());
        using var manager = await StaffAccounts.SignInAsync(_host, "manager", SetupData.ManagerPassword);
        Assert.Equal(HttpStatusCode.OK, (await manager.GetAsync($"{Building}/files/{used.Id}")).StatusCode);
        await AssertNotFoundAsync(manager, $"files/{unused.Id}");
    }

    private List<string> StoredKeys() => Directory.Exists(_host.Factory.FilesPath)
        ? [.. Directory.GetFiles(_host.Factory.FilesPath, "*", SearchOption.AllDirectories).Select(f => Path.GetFileName(f)!)]
        : [];

    private static async Task AssertNotFoundAsync(ApiClient client, string path)
    {
        using var response = await client.GetAsync(path);
        await ApiClient.AssertProblemAsync(response, HttpStatusCode.NotFound, "http.not_found");
    }

    private static async Task AssertFieldAsync(ApiClient client, OpenTicketRequest request, string code)
    {
        using var response = await client.PostAsync(Tickets, request);
        var problem = await ApiClient.AssertProblemAsync(response, HttpStatusCode.BadRequest, "validation.invalid_request");
        var error = Assert.Single(problem.GetProperty("errors").EnumerateArray());
        Assert.Equal(("fileIds", code), (error.GetProperty("field").GetString(), error.GetProperty("code").GetString()));
    }
}
