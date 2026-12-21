using BuildingHub.Domain.Files;
using BuildingHub.Infrastructure.Files;
using BuildingHub.Tests.Shared;
using SkiaSharp;

namespace BuildingHub.Infrastructure.Tests.Files;

/// <summary>Images are encoded again without metadata, upright (R-0017 FR-2).</summary>
public sealed class SkiaImageCleanerTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(SKEncodedImageFormat.Jpeg, FileType.Jpeg)]
    [InlineData(SKEncodedImageFormat.Png, FileType.Png)]
    [InlineData(SKEncodedImageFormat.Webp, FileType.WebP)]
    public async Task An_image_keeps_its_format_size_and_colours(SKEncodedImageFormat format, FileType type)
    {
        using var cleaner = new SkiaImageCleaner();

        var cleaned = (await cleaner.CleanAsync(SampleImages.Encode(format), type, Token)).Value;

        Assert.Equal(type, FileTypes.Detect(cleaned));
        using var bitmap = SKBitmap.Decode(cleaned);
        Assert.Equal((64, 32), (bitmap.Width, bitmap.Height));
        AssertRed(bitmap.GetPixel(8, 16));
        AssertBlue(bitmap.GetPixel(56, 16));
    }

    [Fact]
    [Trait("AC", "R-0017.AC-2")]
    public async Task Metadata_and_hidden_content_are_gone()
    {
        using var cleaner = new SkiaImageCleaner();
        byte[] photo = [.. SampleImages.PhotoWithLocation(), .. "<script>hidden</script>"u8];
        Assert.True(photo.AsSpan().IndexOf("Exif"u8) > 0);

        var cleaned = (await cleaner.CleanAsync(photo, FileType.Jpeg, Token)).Value;

        Assert.Equal(-1, cleaned.AsSpan().IndexOf("Exif"u8));
        Assert.Equal(-1, cleaned.AsSpan().IndexOf("hidden"u8));
    }

    /// <summary>The red half lies left in the stored pixels; each EXIF orientation says where it is shown.</summary>
    [Theory]
    [InlineData(1, 64, 32, 8, 16, 56, 16)]
    [InlineData(2, 64, 32, 56, 16, 8, 16)]
    [InlineData(3, 64, 32, 56, 16, 8, 16)]
    [InlineData(4, 64, 32, 8, 16, 56, 16)]
    [InlineData(5, 32, 64, 16, 8, 16, 56)]
    [InlineData(6, 32, 64, 16, 8, 16, 56)]
    [InlineData(7, 32, 64, 16, 56, 16, 8)]
    [InlineData(8, 32, 64, 16, 56, 16, 8)]
    public async Task A_photo_is_turned_upright_before_its_orientation_is_dropped(int orientation, int width, int height, int redX, int redY, int blueX, int blueY)
    {
        using var cleaner = new SkiaImageCleaner();

        var cleaned = (await cleaner.CleanAsync(SampleImages.PhotoWithLocation((ushort)orientation), FileType.Jpeg, Token)).Value;

        using var bitmap = SKBitmap.Decode(cleaned);
        Assert.Equal((width, height), (bitmap.Width, bitmap.Height));
        AssertRed(bitmap.GetPixel(redX, redY));
        AssertBlue(bitmap.GetPixel(blueX, blueY));
    }

    [Fact]
    public async Task A_damaged_image_is_refused()
    {
        using var cleaner = new SkiaImageCleaner();
        var png = SampleImages.Encode(SKEncodedImageFormat.Png);

        Assert.Equal(FileErrors.ImageUnreadable, (await cleaner.CleanAsync(png[..(png.Length / 2)], FileType.Png, Token)).Errors[0].Code);
        Assert.Equal(FileErrors.ImageUnreadable, (await cleaner.CleanAsync([0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3], FileType.Jpeg, Token)).Errors[0].Code);
    }

    [Fact]
    public async Task A_small_file_with_a_very_large_picture_is_refused_before_decoding()
    {
        using var cleaner = new SkiaImageCleaner();
        var png = SampleImages.Encode(SKEncodedImageFormat.Png);

        // The size in the header, 30,000 by 30,000, with a matching checksum.
        byte[] size = [0, 0, 0x75, 0x30, 0, 0, 0x75, 0x30];
        size.CopyTo(png, 16);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(29), Crc32(png.AsSpan(12, 17)));

        Assert.Equal(FileErrors.ImageTooLarge, (await cleaner.CleanAsync(png, FileType.Png, Token)).Errors[0].Code);
    }

    private static uint Crc32(ReadOnlySpan<byte> data)
    {
        var crc = uint.MaxValue;
        foreach (var b in data)
        {
            crc ^= b;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) == 1 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
            }
        }

        return ~crc;
    }

    private static void AssertRed(SKColor color) => Assert.True(color.Red > 200 && color.Blue < 60, color.ToString());

    private static void AssertBlue(SKColor color) => Assert.True(color.Blue > 200 && color.Red < 60, color.ToString());
}
