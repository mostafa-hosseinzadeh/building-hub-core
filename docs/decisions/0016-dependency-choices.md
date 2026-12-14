# 0016 — Approved dependencies and excluded libraries

- **Status:** accepted
- **Date:** 2026-12-11
- **Deciders:** Project owner
- **Requirements:** R-0019

## Context

Every dependency must have an AGPL-compatible licence and be approved (agents.approvalRequiredFor: new-dependency).

## Options considered

Each need was matched with a library or the platform. MediatR and AutoMapper moved to commercial licences; QuestPDF has a revenue-limited community licence; EPPlus is commercial.

## Decision

Approved: EF Core 10 and Npgsql provider; Microsoft.FluentUI.AspNetCore.Components; Microsoft.FeatureManagement; Serilog with Serilog.Sinks.File; ClosedXML; CsvHelper (Apache-2.0); AWSSDK.S3; MailKit; SkiaSharp and HarfBuzzSharp; tests: xUnit, bUnit, Testcontainers, Playwright for .NET, Deque.AxeCore.Playwright, ArchUnitNET. Fonts: Vazirmatn (OFL-1.1). Excluded: MediatR, AutoMapper, QuestPDF, EPPlus.

Added 2026-12-11, approved by the owner (Microsoft .NET platform packages, MIT): Microsoft.AspNetCore.OpenApi; Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore; Microsoft.AspNetCore.Mvc.Testing (tests); Microsoft.Extensions.Localization; Microsoft.EntityFrameworkCore.Design and Microsoft.EntityFrameworkCore.Relational; Microsoft.AspNetCore.Components.WebAssembly and Microsoft.AspNetCore.Components.WebAssembly.Server; the SkiaSharp and HarfBuzzSharp Linux native asset packages.

Added 2026-12-12, approved by the owner for milestone 1: Microsoft.AspNetCore.Identity.EntityFrameworkCore (MIT, the Identity stores chosen in ADR 0013); QRCoder (MIT, no dependencies) for the TOTP enrolment QR code and, later, the statement QR link.

## Consequences

Exact versions are verified for .NET 10 and pinned centrally in Directory.Packages.props in milestone 0. Any further dependency needs a new approval.

Added 2026-12-12, approved by the owner for Windows shared hosting (ADR 0017, all MIT): Microsoft.EntityFrameworkCore.SqlServer; Testcontainers.MsSql (tests); SkiaSharp.NativeAssets.Win32 and HarfBuzzSharp.NativeAssets.Win32. The messenger bots add none (ADR 0018).

Added 2026-12-14, approved by the owner with step 1.6: two transitive native packages of the SQL Server driver that are not open source but may be redistributed in applications under Microsoft's own terms — `Microsoft.Data.SqlClient.SNI.runtime` (the driver's network layer on Windows) and `Microsoft.Identity.Client.NativeInterop` (through `Azure.Identity`; BuildingHub does not use Entra sign-in). They cannot be removed while the SQL Server provider is used. The licence check accepts them only through `build/license-overrides.txt` as `LicenseRef-Microsoft-Redistributable`; any other package with that licence still fails.

Added 2026-12-13, approved by the owner for the shared-hosting deploy tool (R-0022 FR-9): FluentFTP (MIT) for FTPS, because .NET's `FtpWebRequest` is obsolete (SYSLIB0014). Tests use an FTPS server image through the existing Testcontainers package.
