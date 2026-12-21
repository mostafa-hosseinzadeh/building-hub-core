using System.Buffers.Binary;
using SkiaSharp;

namespace BuildingHub.Tests.Shared;

/// <summary>Synthetic pictures for the file tests, drawn here so that no real photo is ever committed.</summary>
internal static class SampleImages
{
    /// <summary>A picture whose left half is red and right half blue.</summary>
    public static byte[] Encode(SKEncodedImageFormat format, int width = 64, int height = 32)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque));
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Red);
            using var blue = new SKPaint { Color = SKColors.Blue };
            canvas.DrawRect(width / 2, 0, width - (width / 2), height, blue);
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(format, 90);
        return data.ToArray();
    }

    /// <summary>A JPEG as a phone saves it: EXIF metadata with an orientation and a GPS latitude (synthetic).</summary>
    public static byte[] PhotoWithLocation(ushort orientation = 1)
    {
        var jpeg = Encode(SKEncodedImageFormat.Jpeg);
        var tiff = new byte[92];
        var s = tiff.AsSpan();
        "II*\0"u8.CopyTo(s);
        BinaryPrimitives.WriteUInt32LittleEndian(s[4..], 8);
        BinaryPrimitives.WriteUInt16LittleEndian(s[8..], 2);
        Entry(s[10..], 0x0112, 3, 1, orientation);
        Entry(s[22..], 0x8825, 4, 1, 38);
        BinaryPrimitives.WriteUInt16LittleEndian(s[38..], 2);
        Entry(s[40..], 0x0001, 2, 2, 'N');
        Entry(s[52..], 0x0002, 5, 3, 68);
        foreach (var (at, value) in new (int, uint)[] { (68, 10), (72, 1), (76, 20), (80, 1), (84, 30), (88, 1) })
        {
            BinaryPrimitives.WriteUInt32LittleEndian(s[at..], value);
        }

        byte[] body = [.. "Exif\0\0"u8, .. tiff];
        var size = body.Length + 2;
        return [0xFF, 0xD8, 0xFF, 0xE1, (byte)(size >> 8), (byte)size, .. body, .. jpeg.AsSpan(2)];
    }

    public static byte[] Pdf(string text = "sample") => System.Text.Encoding.ASCII.GetBytes($"%PDF-1.4\n% {text}\n%%EOF\n");

    private static void Entry(Span<byte> at, ushort tag, ushort type, uint count, uint value)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(at, tag);
        BinaryPrimitives.WriteUInt16LittleEndian(at[2..], type);
        BinaryPrimitives.WriteUInt32LittleEndian(at[4..], count);
        BinaryPrimitives.WriteUInt32LittleEndian(at[8..], value);
    }
}
