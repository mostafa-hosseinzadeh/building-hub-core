# Spike M0 step 0.6: statements with SkiaSharp and HarfBuzzSharp

- **Date:** 2026-12-11
- **Question:** Can SkiaSharp with HarfBuzzSharp draw Persian statements correctly (joined letters, right-to-left tables, numbers inside Persian text) as a 1080-pixel PNG and an A4 PDF, in the production image? (ADR 0008)
- **Result:** Yes. ADR 0008 stands.

## What was built

- Port `IStatementRenderer` and model `StatementDocument` in Application: every text arrives localized and formatted, so the renderer only lays out.
- `SkiaStatementRenderer` in Infrastructure: header, table with a total row, footer; PNG 1080 px wide and as tall as its content; A4 PDF with page breaks that repeat the table header and number the pages.
- Vazirmatn Regular and Bold (static TTF, OFL-1.1) embedded in the assembly; the PDF embeds subsets (`/FontFile2`).
- `BidiLine`: a reduced Unicode bidirectional algorithm (number separators, numbers after Latin, neutrals, levels, run reordering). HarfBuzz shapes text but does not reorder mixed-direction lines; without this, Persian digits inside Persian text come out reversed.
- Packages (MIT): SkiaSharp 4.159.0, SkiaSharp.HarfBuzz 4.159.0, HarfBuzzSharp 15.0.0.100, and the Linux native assets (`SkiaSharp.NativeAssets.Linux.NoDependencies`, `HarfBuzzSharp.NativeAssets.Linux`).

## Evidence

| Check | Result |
| --- | --- |
| Golden images, Persian and English (`tests/BuildingHub.Infrastructure.Tests/Statements/Golden/`) | Rendered and committed for the owner's review |
| PDF | Valid, A4 (595.28 × 841.89 pt), fonts embedded; 80 rows continue on three pages |
| Bidi cases | Persian with Persian digits, dates, grouped amounts, parentheses, Latin words, Persian names inside English |
| Runtime image | All 14 renderer tests pass inside `mcr.microsoft.com/dotnet/aspnet:10.0-noble` |

## Findings and decisions

1. **The official .NET 10 images are Ubuntu 24.04, not Debian.** ADR 0007 and 0008 said "Debian-based"; what matters is glibc for the native libraries, which Ubuntu provides. The Dockerfile and `release.sh` now pin `10.0-noble` so the distribution cannot change silently.
2. **Golden images change only on purpose.** When a layout changes, run the tests with `BUILDINGHUB_UPDATE_GOLDEN=1`, look at the new images, and commit them. The comparison tolerates small anti-aliasing differences (0.2% of pixels).
3. **Line breaking is not done yet.** Long descriptions are cut at the cell edge. Wrapping with the same bidi runs is planned with the real statements (M5).
4. The renderer is not yet called by the API; endpoints come with R-0014 in M5.

## Owner review

Please look at `statement-fa.png` and `statement-en.png` in `tests/BuildingHub.Infrastructure.Tests/Statements/Golden/` (synthetic data) and say whether the layout, font size and alignment are acceptable as a starting point.
