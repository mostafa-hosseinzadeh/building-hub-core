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

## Consequences

Exact versions are verified for .NET 10 and pinned centrally in Directory.Packages.props in milestone 0. Any further dependency needs a new approval.
