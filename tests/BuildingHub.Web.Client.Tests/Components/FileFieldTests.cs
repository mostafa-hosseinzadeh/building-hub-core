using System.Net;
using BuildingHub.Contracts.Files;
using BuildingHub.Web.Client.Components;
using Bunit;
using Microsoft.AspNetCore.Components.Forms;

namespace BuildingHub.Web.Client.Tests.Components;

/// <summary>The file field of the forms (R-0017 FR-1, FR-2).</summary>
public sealed class FileFieldTests() : ClientTestContext("en")
{
    private readonly FileSelection _files = new();

    private IRenderedComponent<FileField> Field(int max = 5, bool imagesOnly = false) =>
        Render<FileField>(p => p.Add(f => f.Label, "Files").Add(f => f.Id, "files").Add(f => f.Selection, _files).Add(f => f.Max, max).Add(f => f.ImagesOnly, imagesOnly));

    [Fact]
    public async Task Chosen_files_are_uploaded_with_the_antiforgery_token_and_may_be_removed()
    {
        await SignInAsync();
        Api.Json("POST files", new FileItem(41, "minutes.pdf", "application/pdf", 4));
        var field = Field();

        field.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("%PDF", "minutes.pdf"));

        field.WaitForAssertion(() => Assert.Equal([41], _files.Ids));
        var upload = Api.Posts("files").Single();
        Assert.Equal("csrf-token", upload.Csrf);
        Assert.Contains("name=file", upload.Body, StringComparison.Ordinal);
        Assert.False(_files.Uploading);
        await field.Find("button[aria-label='Remove minutes.pdf']").ClickAsync();
        Assert.Null(_files.Ids);
    }

    [Fact]
    public void A_refused_file_is_named_with_the_reason_and_the_others_are_kept()
    {
        Api.On("POST files", r => r.Body!.Contains("broken", StringComparison.Ordinal)
            ? FakeApi.ProblemResponse(HttpStatusCode.BadRequest, "files.image_unreadable")
            : FakeApi.Respond(new FileItem(41, "minutes.pdf", "application/pdf", 4)));
        var field = Field();

        field.FindComponent<InputFile>().UploadFiles(
            InputFileContent.CreateFromText("x", "minutes.docx"),
            InputFileContent.CreateFromText("%PDF", "minutes.pdf"),
            InputFileContent.CreateFromText("x", "broken.png"));

        field.WaitForAssertion(() => Assert.Equal(2, field.FindAll("[role=alert] p").Count));
        Assert.Contains("minutes.docx: Only JPEG, PNG and WebP images and PDF files are accepted.", field.Find("[role=alert]").TextContent, StringComparison.Ordinal);
        Assert.Contains("broken.png: The image is damaged or incomplete.", field.Find("[role=alert]").TextContent, StringComparison.Ordinal);
        Assert.Equal([41], _files.Ids);
        Assert.Equal(2, Api.Posts("files").Count());
        Assert.Equal("true", field.Find("input").GetAttribute("aria-invalid"));
    }

    [Fact]
    public void A_document_over_the_limit_is_not_sent()
    {
        var field = Field();

        field.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromBinary(new byte[FileLimits.DefaultMaxSize + 1], "scan.pdf"));

        field.WaitForAssertion(() => Assert.Contains("The file is larger than 512 KB.", field.Markup, StringComparison.Ordinal));
        Assert.Empty(Api.Posts("files"));
    }

    [Fact]
    public void No_more_files_than_the_record_takes()
    {
        Api.Json("POST files", new FileItem(41, "a.pdf", "application/pdf", 4));
        var field = Field(max: 2);

        field.FindComponent<InputFile>().UploadFiles(
            InputFileContent.CreateFromText("x", "a.pdf"), InputFileContent.CreateFromText("x", "b.pdf"), InputFileContent.CreateFromText("x", "c.pdf"));

        field.WaitForAssertion(() => Assert.Contains("c.pdf: Too many files.", field.Find("[role=alert]").TextContent, StringComparison.Ordinal));
        Assert.Equal(2, _files.Files.Count);
        Assert.True(field.Find("input").HasAttribute("disabled"));
    }

    [Fact]
    public void A_screenshot_is_an_image()
    {
        var field = Field(max: 1, imagesOnly: true);
        Assert.Equal("image/jpeg,image/png,image/webp", field.Find("input").GetAttribute("accept"));

        field.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("%PDF", "screen.pdf"));

        field.WaitForAssertion(() => Assert.Contains("screen.pdf: Only JPEG, PNG and WebP images are accepted here.", field.Find("[role=alert]").TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public void A_building_with_a_higher_limit_takes_a_larger_document()
    {
        Api.Json("POST files", new FileItem(41, "scan.pdf", "application/pdf", 900_000));
        var field = Render<FileField>(p => p.Add(f => f.Label, "Files").Add(f => f.Id, "files").Add(f => f.Selection, _files).Add(f => f.MaxSize, 1024 * 1024));
        Assert.Contains("up to 1 MB each", field.Markup, StringComparison.Ordinal);

        field.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromBinary(new byte[900_000], "scan.pdf"));

        field.WaitForAssertion(() => Assert.Equal([41], _files.Ids));
    }

    [Theory]
    [InlineData("image/jpeg", "image/jpeg")]
    [InlineData("image/webp", "image/jpeg")]
    [InlineData("image/png", "image/png")]
    [InlineData("application/pdf", null)]
    public void Only_pictures_are_made_smaller(string type, string? expected) => Assert.Equal(expected, UploadRules.ShrunkType(type));

    [Fact]
    public void An_image_opens_and_a_pdf_downloads()
    {
        var links = Render<FileLinks>(p => p.Add(f => f.Files, [new FileItem(1, "photo.jpg", "image/jpeg", 1), new FileItem(2, "bill.pdf", "application/pdf", 1)])).FindAll("a");

        Assert.Equal("_blank", links[0].GetAttribute("target"));
        Assert.Equal("api/buildinghub/v1/files/1", links[0].GetAttribute("href"));
        Assert.True(links[1].HasAttribute("download"));
    }
}
