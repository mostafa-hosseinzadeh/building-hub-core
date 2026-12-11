using BuildingHub.Application.Statements;
using HarfBuzzSharp;
using SkiaSharp;
using SkiaSharp.HarfBuzz;

namespace BuildingHub.Infrastructure.Statements;

/// <summary>
/// Draws statements with SkiaSharp, shaping text with HarfBuzz (ADR 0008). Layout is in PDF points on an A4-wide
/// page (595.28 × 841.89); the PNG is the same layout scaled to 1080 pixels wide and as tall as its content.
/// </summary>
public sealed class SkiaStatementRenderer : IStatementRenderer, IDisposable
{
    // A4 in PDF points (210 × 297 mm).
    private const float PageWidth = 595.28f;
    private const float PageHeight = 841.89f;
    private const float Margin = 36f;
    private const float RowHeight = 20f;
    private const float CellPadding = 5f;
    private const int PngWidth = 1080;

    private static readonly SKColor Ink = new(0x24, 0x24, 0x24);
    private static readonly SKColor Muted = new(0x61, 0x61, 0x61);
    private static readonly SKColor Rule = new(0xD1, 0xD1, 0xD1);
    private static readonly SKColor HeaderFill = new(0xF0, 0xF0, 0xF0);
    private static readonly SKColor TotalFill = new(0xE6, 0xEE, 0xF7);

    private readonly SKTypeface _regular = LoadTypeface("Vazirmatn-Regular.ttf");
    private readonly SKTypeface _bold = LoadTypeface("Vazirmatn-Bold.ttf");

    public byte[] RenderPng(StatementDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var contentHeight = HeaderHeight + ((document.Rows.Count + 2) * RowHeight) + FooterHeight + (2 * Margin);
        var scale = PngWidth / PageWidth;
        var info = new SKImageInfo(PngWidth, (int)Math.Ceiling(contentHeight * scale), SKColorType.Rgba8888, SKAlphaType.Premul);

        using var surface = SKSurface.Create(info);
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.White);
        canvas.Scale(scale);
        var y = DrawHeader(canvas, document, Margin);
        y = DrawTable(canvas, document, document.Rows, y, includeTotal: true);
        DrawFooter(canvas, document, y + 12f, pageLabel: null);

        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    public byte[] RenderPdf(StatementDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var metadata = new SKDocumentPdfMetadata
        {
            Title = document.Title,
            Creator = "BuildingHub Core",
            Producer = "BuildingHub Core",
            RasterDpi = 300,
        };

        var firstPageRows = (int)((PageHeight - (2 * Margin) - HeaderHeight - FooterHeight) / RowHeight) - 2;
        var otherPageRows = (int)((PageHeight - (2 * Margin) - FooterHeight) / RowHeight) - 2;
        var pages = new List<IReadOnlyList<IReadOnlyList<string>>>();
        var remaining = document.Rows.AsEnumerable();
        var take = firstPageRows;
        do
        {
            pages.Add([.. remaining.Take(take)]);
            remaining = remaining.Skip(take);
            take = otherPageRows;
        }
        while (remaining.Any());

        using var stream = new MemoryStream();
        using (var pdf = SKDocument.CreatePdf(stream, metadata))
        {
            for (var page = 0; page < pages.Count; page++)
            {
                var canvas = pdf.BeginPage(PageWidth, PageHeight);
                var y = page == 0 ? DrawHeader(canvas, document, Margin) : Margin;
                y = DrawTable(canvas, document, pages[page], y, includeTotal: page == pages.Count - 1);
                DrawFooter(canvas, document, y + 12f, pages.Count > 1 ? $"{page + 1}/{pages.Count}" : null);
                pdf.EndPage();
            }

            pdf.Close();
        }

        return stream.ToArray();
    }

    public void Dispose()
    {
        _regular.Dispose();
        _bold.Dispose();
    }

    private static float HeaderHeight => 74f;

    private static float FooterHeight => 30f;

    private float DrawHeader(SKCanvas canvas, StatementDocument document, float top)
    {
        var align = document.RightToLeft ? Align.Right : Align.Left;
        var rtl = document.RightToLeft;
        DrawLine(canvas, document.BuildingName, Margin, PageWidth - Margin, top + 16f, align, _bold, 15f, Ink, rtl);
        DrawLine(canvas, document.Title, Margin, PageWidth - Margin, top + 38f, align, _bold, 12f, Ink, rtl);
        DrawLine(canvas, document.Subtitle, Margin, PageWidth - Margin, top + 56f, align, _regular, 9.5f, Muted, rtl);
        using var rule = new SKPaint { Color = Rule, StrokeWidth = 0.75f, IsAntialias = true };
        canvas.DrawLine(Margin, top + HeaderHeight - 8f, PageWidth - Margin, top + HeaderHeight - 8f, rule);
        return top + HeaderHeight;
    }

    private float DrawTable(SKCanvas canvas, StatementDocument document, IReadOnlyList<IReadOnlyList<string>> rows, float top, bool includeTotal)
    {
        var rtl = document.RightToLeft;
        var edges = ColumnEdges(document.Columns, rtl);
        using var fill = new SKPaint { Style = SKPaintStyle.Fill };
        using var rule = new SKPaint { Color = Rule, StrokeWidth = 0.5f, IsAntialias = true, Style = SKPaintStyle.Stroke };

        var y = top;
        fill.Color = HeaderFill;
        canvas.DrawRect(Margin, y, PageWidth - (2 * Margin), RowHeight, fill);
        DrawRow(canvas, document.Columns.Select(c => c.Header).ToList(), document.Columns, edges, y, _bold, rtl, header: true);
        y += RowHeight;

        foreach (var row in rows)
        {
            DrawRow(canvas, row, document.Columns, edges, y, _regular, rtl, header: false);
            canvas.DrawLine(Margin, y + RowHeight, PageWidth - Margin, y + RowHeight, rule);
            y += RowHeight;
        }

        if (includeTotal)
        {
            fill.Color = TotalFill;
            canvas.DrawRect(Margin, y, PageWidth - (2 * Margin), RowHeight, fill);
            DrawRow(canvas, document.TotalRow, document.Columns, edges, y, _bold, rtl, header: false);
            y += RowHeight;
        }

        canvas.DrawRect(Margin, top, PageWidth - (2 * Margin), y - top, rule);
        return y;
    }

    private static void DrawRow(SKCanvas canvas, IReadOnlyList<string> cells, IReadOnlyList<StatementColumn> columns, (float Left, float Right)[] edges, float top, SKTypeface typeface, bool rtl, bool header)
    {
        for (var c = 0; c < columns.Count && c < cells.Count; c++)
        {
            // Amounts line up on their end edge (left in right-to-left tables); text starts at the reading start.
            var align = header ? Align.Center : columns[c].IsAmount ? (rtl ? Align.Left : Align.Right) : (rtl ? Align.Right : Align.Left);
            DrawLine(canvas, cells[c], edges[c].Left + CellPadding, edges[c].Right - CellPadding, top + 13.5f, align, typeface, 9f, Ink, rtl);
        }
    }

    private void DrawFooter(SKCanvas canvas, StatementDocument document, float top, string? pageLabel)
    {
        var rtl = document.RightToLeft;
        DrawLine(canvas, document.Footer, Margin, PageWidth - Margin, top + 10f, rtl ? Align.Right : Align.Left, _regular, 8f, Muted, rtl);
        if (pageLabel is not null)
        {
            DrawLine(canvas, pageLabel, Margin, PageWidth - Margin, top + 10f, rtl ? Align.Left : Align.Right, _regular, 8f, Muted, rtl);
        }
    }

    private static (float Left, float Right)[] ColumnEdges(IReadOnlyList<StatementColumn> columns, bool rtl)
    {
        var total = columns.Sum(c => c.Width);
        var available = PageWidth - (2 * Margin);
        var edges = new (float, float)[columns.Count];
        var x = rtl ? PageWidth - Margin : Margin;
        for (var i = 0; i < columns.Count; i++)
        {
            var width = available * columns[i].Width / total;
            edges[i] = rtl ? (x - width, x) : (x, x + width);
            x += rtl ? -width : width;
        }

        return edges;
    }

    private enum Align
    {
        Left,
        Center,
        Right,
    }

    /// <summary>Draws one line between <paramref name="left"/> and <paramref name="right"/>; text that does not fit is cut at the far edge.</summary>
    private static void DrawLine(SKCanvas canvas, string text, float left, float right, float baseline, Align align, SKTypeface typeface, float size, SKColor color, bool rtl)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        using var font = new SKFont(typeface, size) { Subpixel = true, Edging = SKFontEdging.SubpixelAntialias, Hinting = SKFontHinting.None };
        using var shaper = new SKShaper(typeface);
        var shaped = BidiLine.VisualRuns(text, rtl).Select(run => Shape(shaper, font, run)).ToList();
        var width = shaped.Sum(s => s.Width);

        var x = align switch
        {
            Align.Left => left,
            Align.Center => left + ((right - left - width) / 2),
            _ => right - width,
        };

        canvas.Save();
        canvas.ClipRect(new SKRect(left - 1f, baseline - (size * 1.6f), right + 1f, baseline + (size * 0.8f)));
        using var paint = new SKPaint { Color = color, IsAntialias = true };
        foreach (var (glyphs, points, runWidth) in shaped)
        {
            if (glyphs.Length > 0)
            {
                using var builder = new SKTextBlobBuilder();
                builder.AddPositionedRun(glyphs, font, points);
                using var blob = builder.Build();
                canvas.DrawText(blob, x, baseline, paint);
            }

            x += runWidth;
        }

        canvas.Restore();
    }

    private static (ushort[] Glyphs, SKPoint[] Points, float Width) Shape(SKShaper shaper, SKFont font, BidiLine.Run run)
    {
        using var buffer = new HarfBuzzSharp.Buffer();
        buffer.AddUtf16(run.Text);
        buffer.GuessSegmentProperties();
        buffer.Direction = run.RightToLeft ? Direction.RightToLeft : Direction.LeftToRight;
        var result = shaper.Shape(buffer, 0, 0, font);
        return ([.. result.Codepoints.Select(c => (ushort)c)], result.Points, result.Width);
    }

    private static SKTypeface LoadTypeface(string file)
    {
        var name = "BuildingHub.Infrastructure.Statements.Fonts." + file;
        using var stream = typeof(SkiaStatementRenderer).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Embedded font {name} is missing.");
        return SKTypeface.FromStream(stream)
            ?? throw new InvalidOperationException($"Font {file} could not be loaded.");
    }
}
