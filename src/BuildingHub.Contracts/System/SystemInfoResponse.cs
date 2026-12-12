namespace BuildingHub.Contracts.System;

/// <summary>Shown on the About page. <see cref="SourceCodeUrl"/> fulfils the AGPL network-use offer (ADR 0012).</summary>
public sealed record SystemInfoResponse(string Version, string SourceCodeUrl);
