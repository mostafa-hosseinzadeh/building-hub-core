using System.Globalization;
using BuildingHub.Application.Common;
using BuildingHub.Application.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace BuildingHub.Application.People;

/// <summary>Converts stored bank numbers of every building to what <c>Security:BankIdentifiers:EncryptAtRest</c> says
/// now, encrypted or plain (R-0020 NFR-2, R-0027 NFR-1). Rows are picked by state, so there is nothing to do while the
/// setting stays. A number whose keys are missing counts as failed and is left as it is. Hourly; the checkpoint is the
/// last row looked at.</summary>
public sealed partial class BankIdentifierEncryptionJob(IAppDb db, IBankNumberProtector protector, ILogger<BankIdentifierEncryptionJob> logger) : IJob
{
    public const int BatchSize = 200;

    public string Name => "BankIdentifierEncryption";

    public TimeSpan DefaultPeriod => TimeSpan.FromHours(1);

    public async Task<JobChunkResult> RunChunkAsync(JobContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var last = long.TryParse(context.Checkpoint, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0;
        var encrypts = protector.Encrypts;

        // Every building's rows: the job works in none, and changes nothing a building sees.
        var rows = await db.PaymentDetails.IgnoreQueryFilters().AsNoTracking()
            .Where(d => d.IsEncrypted != encrypts && d.Id > last)
            .OrderBy(d => d.Id)
            .Select(d => new { d.Id, d.Value, d.IsEncrypted })
            .Take(BatchSize)
            .ToListAsync(context.CancellationToken);
        var (processed, failed) = (0, 0);
        foreach (var row in rows)
        {
            if (context.TimeIsUp && processed > 0)
            {
                return new JobChunkResult(processed, failed, Checkpoint: last.ToString(CultureInfo.InvariantCulture));
            }

            processed++;
            last = row.Id;
            if (protector.Reveal(row.Value, row.IsEncrypted) is not { } number)
            {
                failed++;
                LogUnreadable(logger, row.Id);
                continue;
            }

            // Only while the row still holds what was read: a change made meanwhile is stored the new way already.
            var stored = protector.Protect(number);
            await db.PaymentDetails.IgnoreQueryFilters()
                .Where(d => d.Id == row.Id && d.Value == row.Value)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(d => d.Value, stored.Value)
                        .SetProperty(d => d.LookupKey, stored.LookupKey)
                        .SetProperty(d => d.IsEncrypted, stored.IsEncrypted),
                    context.CancellationToken);
        }

        return new JobChunkResult(processed, failed, Checkpoint: rows.Count == BatchSize ? last.ToString(CultureInfo.InvariantCulture) : null);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Payment detail {Id} cannot be decrypted with the configured keys.")]
    private static partial void LogUnreadable(ILogger logger, long id);
}
