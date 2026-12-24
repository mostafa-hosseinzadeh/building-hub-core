using System.Text.Json;
using BuildingHub.Application.Ledger;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace BuildingHub.Infrastructure.Logs;

/// <summary>Keeps the seal heads in <c>ledger-seal-heads.json</c> beside the log files (ADR 0025), where someone who holds
/// only the database cannot change them. Each new head is also logged. Without a log folder nothing is kept, which is
/// logged as a warning. Only the job writes the file, under its lease.</summary>
public sealed partial class LedgerSealHeadsFile(IConfiguration configuration, IHostEnvironment environment, ILogger<LedgerSealHeadsFile> logger) : ILedgerSealHeads
{
    public const string FileName = "ledger-seal-heads.json";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private readonly string? _path = LogFolder.Of(configuration, environment) is { } folder ? Path.Combine(folder, FileName) : null;

    /// <inheritdoc/>
    public async Task<IReadOnlyList<SealHead>> OfBuildingAsync(long building, CancellationToken cancellationToken) =>
        [.. (await ReadAsync(cancellationToken)).Where(h => h.Building == building)];

    /// <inheritdoc/>
    public async Task RecordAsync(SealHead head, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(head);
        LogHead(logger, head.Building, head.FiscalYear, head.Number, head.Signature);
        if (_path is null)
        {
            LogNotKept(logger);
            return;
        }

        var heads = (await ReadAsync(cancellationToken)).Where(h => (h.Building, h.FiscalYear) != (head.Building, head.FiscalYear))
            .Append(head).OrderBy(h => h.Building).ThenBy(h => h.FiscalYear);
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);

        // Replaced in one step, so a stop halfway leaves the old file.
        var temporary = _path + ".tmp";
        await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(heads, Json), cancellationToken);
        File.Move(temporary, _path, overwrite: true);
    }

    /// <summary>A file that cannot be read fails the job, which is an alert too: it was damaged or changed.</summary>
    private async Task<List<SealHead>> ReadAsync(CancellationToken cancellationToken) =>
        _path is not null && File.Exists(_path)
            ? JsonSerializer.Deserialize<List<SealHead>>(await File.ReadAllTextAsync(_path, cancellationToken), Json) ?? []
            : [];

    [LoggerMessage(Level = LogLevel.Information, Message = "Seals of building {Building}, fiscal year id {FiscalYear}, checked to entry {Number}, signature {Signature}.")]
    private static partial void LogHead(ILogger logger, long building, long fiscalYear, long number, string signature);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Logging:File:Path is not set, so entries removed from the end of a fiscal year cannot be noticed.")]
    private static partial void LogNotKept(ILogger logger);
}
