using System.Text;
using BuildingHub.Infrastructure.Statements;
using SkiaSharp;

namespace BuildingHub.Infrastructure.Tests.Statements;

/// <summary>
/// Golden-image tests (docs/testing/README.md). When a golden file is missing, or when BUILDINGHUB_UPDATE_GOLDEN=1,
/// the test writes the new image into the source tree and fails, so a person reviews it before committing.
/// </summary>
public sealed class SkiaStatementRendererTests : IDisposable
{
    private readonly SkiaStatementRenderer _renderer = new();

    public void Dispose() => _renderer.Dispose();

    [Theory]
    [InlineData("statement-fa.png", true)]
    [InlineData("statement-en.png", false)]
    public void Png_matches_the_reviewed_golden_image(string golden, bool persian)
    {
        var png = _renderer.RenderPng(persian ? SampleStatements.Persian() : SampleStatements.English());

        using var actual = SKBitmap.Decode(png);
        Assert.Equal(1080, actual.Width);
        CompareWithGolden(golden, png, actual);
    }

    [Fact]
    public void Pdf_is_a4_with_embedded_fonts()
    {
        var pdf = _renderer.RenderPdf(SampleStatements.Persian());
        var text = Encoding.Latin1.GetString(pdf);

        Assert.StartsWith("%PDF-", text, StringComparison.Ordinal);
        var box = System.Text.RegularExpressions.Regex.Match(text, @"/MediaBox \[0 0 ([\d.]+) ([\d.]+)\]");
        Assert.True(box.Success);
        Assert.InRange(double.Parse(box.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), 594.3, 596.3);
        Assert.InRange(double.Parse(box.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture), 840.9, 842.9);
        Assert.Contains("/FontFile2", text, StringComparison.Ordinal);
        Assert.Equal(1, CountPages(text));
    }

    [Fact]
    public void Long_statements_continue_on_more_pages()
    {
        var pdf = _renderer.RenderPdf(SampleStatements.Persian(rowCount: 80));

        Assert.Equal(3, CountPages(Encoding.Latin1.GetString(pdf)));
    }

    private static int CountPages(string pdf) =>
        pdf.Split("/Type /Page").Length - 1 - (pdf.Split("/Type /Pages").Length - 1);

    private static void CompareWithGolden(string golden, byte[] png, SKBitmap actual)
    {
        var outputPath = Path.Combine(AppContext.BaseDirectory, "Statements", "Golden", golden);
        var sourcePath = Path.Combine(SourceDirectory(), "Statements", "Golden", golden);
        if (Environment.GetEnvironmentVariable("BUILDINGHUB_UPDATE_GOLDEN") == "1" || !File.Exists(outputPath))
        {
            File.WriteAllBytes(sourcePath, png);
            Assert.Fail($"Golden image written to {sourcePath}. Review it, commit it and run the tests again.");
        }

        using var expected = SKBitmap.Decode(File.ReadAllBytes(outputPath));
        Assert.Equal(expected.Width, actual.Width);
        Assert.Equal(expected.Height, actual.Height);

        // Tolerate anti-aliasing differences between machines, not layout changes.
        var different = 0;
        for (var y = 0; y < expected.Height; y++)
        {
            for (var x = 0; x < expected.Width; x++)
            {
                var a = expected.GetPixel(x, y);
                var b = actual.GetPixel(x, y);
                if (Math.Abs(a.Red - b.Red) > 48 || Math.Abs(a.Green - b.Green) > 48 || Math.Abs(a.Blue - b.Blue) > 48)
                {
                    different++;
                }
            }
        }

        var share = (double)different / (expected.Width * expected.Height);
        if (share > 0.002)
        {
            File.WriteAllBytes(Path.Combine(Path.GetTempPath(), "actual-" + golden), png);
            Assert.Fail($"{share:P2} of pixels differ from {golden}; the new image is in {Path.GetTempPath()}actual-{golden}.");
        }
    }

    private static string SourceDirectory([System.Runtime.CompilerServices.CallerFilePath] string path = "") =>
        Path.GetDirectoryName(Path.GetDirectoryName(path))!;
}
