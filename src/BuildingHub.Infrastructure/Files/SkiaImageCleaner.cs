using BuildingHub.Application.Files;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Files;
using SkiaSharp;

namespace BuildingHub.Infrastructure.Files;

/// <summary>
/// Re-encodes images with SkiaSharp (R-0017 FR-2): only the pixels survive, turned upright as the camera's orientation
/// mark said, so EXIF, GPS, comments and anything hidden in the file are gone. One image is decoded at a time and at
/// most <see cref="MaxPixels"/>, because a small file can hold a very large picture and decoding takes four bytes a pixel.
/// </summary>
public sealed class SkiaImageCleaner : IImageCleaner, IDisposable
{
    /// <summary>25 megapixels, which covers what phone cameras save by default.</summary>
    public const long MaxPixels = 25_000_000;

    private const int Quality = 85;

    private readonly SemaphoreSlim _one = new(1);

    public async Task<Result<byte[]>> CleanAsync(byte[] content, FileType type, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        await _one.WaitAsync(cancellationToken);
        try
        {
            return Clean(content, type);
        }
        finally
        {
            _one.Release();
        }
    }

    public void Dispose() => _one.Dispose();

    private static Result<byte[]> Clean(byte[] content, FileType type)
    {
        var format = type switch
        {
            FileType.Jpeg => SKEncodedImageFormat.Jpeg,
            FileType.Png => SKEncodedImageFormat.Png,
            FileType.WebP => SKEncodedImageFormat.Webp,
            _ => throw new ArgumentOutOfRangeException(nameof(type)),
        };
        using var data = SKData.CreateCopy(content);
        using var codec = SKCodec.Create(data);
        if (codec is null || codec.EncodedFormat != format)
        {
            return new DomainError(FileErrors.ImageUnreadable);
        }

        if ((long)codec.Info.Width * codec.Info.Height > MaxPixels)
        {
            return new DomainError(FileErrors.ImageTooLarge);
        }

        // Colours are converted to sRGB here, since the picture's own colour profile goes with the metadata.
        using var srgb = SKColorSpace.CreateSrgb();
        var alpha = codec.Info.AlphaType == SKAlphaType.Opaque ? SKAlphaType.Opaque : SKAlphaType.Premul;
        using var decoded = new SKBitmap(new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, alpha, srgb));
        if (codec.GetPixels(decoded.Info, decoded.GetPixels()) != SKCodecResult.Success)
        {
            return new DomainError(FileErrors.ImageUnreadable);
        }

        using var turned = codec.EncodedOrigin == SKEncodedOrigin.TopLeft ? null : Upright(decoded, codec.EncodedOrigin);
        using var image = SKImage.FromBitmap(turned ?? decoded);
        using var encoded = image.Encode(format, Quality);
        return encoded is null ? new DomainError(FileErrors.ImageUnreadable) : encoded.ToArray();
    }

    private static SKBitmap Upright(SKBitmap source, SKEncodedOrigin origin)
    {
        var (w, h) = (source.Width, source.Height);
        var swapped = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var target = new SKBitmap(source.Info.WithSize(swapped ? h : w, swapped ? w : h));
        using var canvas = new SKCanvas(target);

        // Where the stored x and y axes go in the upright picture: the eight EXIF orientations.
        canvas.SetMatrix(origin switch
        {
            SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, w, 0, 1, 0, 0, 0, 1),
            SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, w, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightTop => new SKMatrix(0, -1, h, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, h, -1, 0, w, 0, 0, 1),
            SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, w, 0, 0, 1),
            _ => SKMatrix.Identity,
        });
        canvas.DrawBitmap(source, 0, 0, SKSamplingOptions.Default);
        canvas.Flush();
        return target;
    }
}
