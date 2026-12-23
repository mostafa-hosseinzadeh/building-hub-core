using System.Globalization;
using BuildingHub.Application.Common;
using BuildingHub.Application.Jobs;
using BuildingHub.Domain.People;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace BuildingHub.Application.People;

/// <summary>Converts stored bank numbers of every building to what <c>Security:BankIdentifiers:EncryptAtRest</c> says
/// now, encrypted or plain (R-0020 NFR-2, R-0027 NFR-1). Rows are picked by state, so there is nothing to do while the
/// setting stays. A number whose keys are missing counts as failed and is left as it is. Hourly; the checkpoint is the
/// table and the last row looked at.</summary>
public sealed partial class BankIdentifierEncryptionJob(IAppDb db, IBankNumberProtector protector, ILogger<BankIdentifierEncryptionJob> logger) : IJob
{
    public const int BatchSize = 200;

    /// <summary>Payment details, what payments were made to, and the numbers of the buildings' accounts.</summary>
    private const int LastTable = 2;

    public string Name => "BankIdentifierEncryption";

    public TimeSpan DefaultPeriod => TimeSpan.FromHours(1);

    public async Task<JobChunkResult> RunChunkAsync(JobContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var parts = (context.Checkpoint ?? "").Split(':');
        var checkpoint = parts.Length == 2
            && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var at)
            && long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var after) ? (Table: at, Last: after) : default;
        var total = new JobChunkResult(0, 0, Checkpoint: At(checkpoint.Table, checkpoint.Last));
        for (var (table, last) = checkpoint; ; (table, last) = (table + 1, 0))
        {
            var room = BatchSize - total.Processed;
            var part = table switch
            {
                0 => await RunAsync(db.PaymentDetails, last, room, context),
                1 => await RunAsync(db.PaidTo, last, room, context),
                _ => await RunAsync(db.MoneyAccountNumbers, last, room, context),
            };
            total = new JobChunkResult(
                total.Processed + part.Processed, total.Failed + part.Failed, Checkpoint: part.Stopped is { } row ? At(table, row) : table < LastTable ? At(table + 1, 0) : null);
            if (total.Checkpoint is null || part.Stopped is not null || context.TimeIsUp)
            {
                return total;
            }
        }
    }

    /// <summary>Converts up to <paramref name="room"/> rows of a table. <c>Stopped</c> is the last row looked at when there
    /// may be more.</summary>
    private async Task<(int Processed, int Failed, long? Stopped)> RunAsync<T>(DbSet<T> table, long last, int room, JobContext context)
        where T : class, IHoldsBankNumber
    {
        var encrypts = protector.Encrypts;

        // Every building's rows: the job works in none, and changes nothing a building sees.
        var rows = await table.IgnoreQueryFilters().AsNoTracking()
            .Where(d => d.IsEncrypted != encrypts && d.Id > last)
            .OrderBy(d => d.Id)
            .Select(d => new { d.Id, d.Value, d.IsEncrypted })
            .Take(room)
            .ToListAsync(context.CancellationToken);
        var (processed, failed) = (0, 0);
        foreach (var row in rows)
        {
            if (context.TimeIsUp && processed > 0)
            {
                return (processed, failed, last);
            }

            processed++;
            last = row.Id;
            if (protector.Reveal(row.Value, row.IsEncrypted) is not { } number)
            {
                failed++;
                LogUnreadable(logger, typeof(T).Name, row.Id);
                continue;
            }

            // Only while the row still holds what was read: a change made meanwhile is stored the new way already.
            var stored = protector.Protect(number);
            await table.IgnoreQueryFilters()
                .Where(d => d.Id == row.Id && d.Value == row.Value)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(d => d.Value, stored.Value)
                        .SetProperty(d => d.LookupKey, stored.LookupKey)
                        .SetProperty(d => d.IsEncrypted, stored.IsEncrypted),
                    context.CancellationToken);
        }

        return (processed, failed, rows.Count == room ? last : null);
    }

    private static string At(int table, long last) => string.Create(CultureInfo.InvariantCulture, $"{table}:{last}");

    [LoggerMessage(Level = LogLevel.Error, Message = "Bank number {Table} {Id} cannot be decrypted with the configured keys.")]
    private static partial void LogUnreadable(ILogger logger, string table, long id);
}
