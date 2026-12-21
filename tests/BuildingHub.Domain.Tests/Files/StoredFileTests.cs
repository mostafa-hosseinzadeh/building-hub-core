using System.Text;
using BuildingHub.Domain.Files;

namespace BuildingHub.Domain.Tests.Files;

/// <summary>The type of an upload by its signature, and the name kept for it (R-0017 FR-1, FR-3).</summary>
public sealed class StoredFileTests
{
    [Fact]
    public void The_signature_decides_the_type()
    {
        Assert.Equal(FileType.Jpeg, FileTypes.Detect([0xFF, 0xD8, 0xFF, 0xE0, 0]));
        Assert.Equal(FileType.Png, FileTypes.Detect([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]));
        Assert.Equal(FileType.WebP, FileTypes.Detect("RIFF\0\0\0\0WEBPVP8 "u8));
        Assert.Equal(FileType.Pdf, FileTypes.Detect("%PDF-1.7"u8));
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html><body>hello</body></html>")]
    [InlineData("RIFF\0\0\0\0WAVE")]
    [InlineData("RIFF")]
    [InlineData("GIF89a")]
    [InlineData("<script></script>%PDF-1.7")]
    [InlineData("MZ")]
    public void Anything_else_has_no_type(string content) => Assert.Null(FileTypes.Detect(Encoding.Latin1.GetBytes(content)));

    [Theory]
    [InlineData("receipt.JPEG", FileType.Jpeg, "receipt.jpg")]
    [InlineData("invoice.exe", FileType.Pdf, "invoice.pdf")]
    [InlineData("C:\\Users\\sample\\scan.png", FileType.Png, "scan.png")]
    [InlineData("../../etc/passwd", FileType.Pdf, "passwd.pdf")]
    [InlineData("bill 1405.09 water", FileType.Pdf, "bill 1405.09 water.pdf")]
    [InlineData("line\r\nbreak.pdf", FileType.Pdf, "linebreak.pdf")]
    [InlineData("photo\u202Egpj.pdf", FileType.Pdf, "photogpj.pdf")]
    [InlineData("رسید می\u200Cشود.pdf", FileType.Pdf, "رسید می\u200Cشود.pdf")]
    [InlineData("..", FileType.Png, "file.png")]
    [InlineData(null, FileType.Png, "file.png")]
    public void A_name_is_cleaned_and_gets_the_real_types_extension(string? name, FileType type, string expected) =>
        Assert.Equal(expected, StoredFile.CleanName(name, type));

    [Fact]
    public void A_long_name_is_cut_without_splitting_a_character()
    {
        var name = StoredFile.CleanName(string.Concat(Enumerable.Repeat("a😀", 100)) + ".pdf", FileType.Pdf);

        Assert.InRange(name.Length, StoredFile.NameMaxLength - 1, StoredFile.NameMaxLength);
        Assert.EndsWith(".pdf", name, StringComparison.Ordinal);
        Assert.Equal(name, Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(name)));
    }

    [Fact]
    public void A_file_has_one_owner()
    {
        var file = StoredFile.Create(new string('a', 64), "a.pdf", FileType.Pdf, 10, new string('A', 64), 1, DateTimeOffset.UnixEpoch);
        file.Link(7, DateTimeOffset.UnixEpoch);

        Assert.Equal(7, file.TenantId);
        Assert.Throws<InvalidOperationException>(() => file.Link(8, DateTimeOffset.UnixEpoch));
    }
}
