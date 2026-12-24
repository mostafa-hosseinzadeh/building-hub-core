using System.Globalization;
using BuildingHub.Application.Common;
using BuildingHub.Application.Jobs;
using BuildingHub.Application.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace BuildingHub.Application.Ledger;

/// <summary>Checks every posted entry of every building against its signed copy (R-0030 FR-3). Each finding is logged as an
/// error that names the building, the fiscal year and the entry number, and counts as failed. Daily; the checkpoint is
/// the building, the fiscal year and the last number checked.</summary>
public sealed partial class LedgerSealJob(IAppDb db, TenantScope scope, LedgerSealCheck check, ILogger<LedgerSealJob> logger) : IJob
{
    /// <summary>How many findings of one chunk are logged one by one; a missing key alone would give one per entry.</summary>
    public const int MaxLogged = 50;

    public string Name => "LedgerSeal";

    public TimeSpan DefaultPeriod => TimeSpan.FromDays(1);

    public async Task<JobChunkResult> RunChunkAsync(JobContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var (building, position) = Parse(context.Checkpoint);
        var buildings = await db.Tenants.AsNoTracking().Where(t => t.Id >= building).OrderBy(t => t.Id)
            .Select(t => new { t.Id, t.Route }).ToListAsync(context.CancellationToken);
        var (processed, failed) = (0, 0);
        foreach (var current in buildings)
        {
            var next = current.Id == building ? position : null;
            do
            {
                if (context.TimeIsUp && processed > 0)
                {
                    LogRest();
                    return new JobChunkResult(processed, failed, Checkpoint: string.Create(CultureInfo.InvariantCulture, $"{current.Id}/{next?.FiscalYear ?? 0}/{next?.Number ?? 0}"));
                }

                SealCheckStep step;
                using (scope.Visit(current.Id))
                {
                    step = await check.StepAsync(next, context.CancellationToken);
                }

                foreach (var finding in step.Findings)
                {
                    if (failed++ < MaxLogged)
                    {
                        LogFinding(logger, finding.Number, finding.FiscalYear, current.Id, current.Route, finding.Rule);
                    }
                }

                processed += step.Checked;
                next = step.Next;
            }
            while (next is not null);
        }

        LogRest();
        return new JobChunkResult(processed, failed);

        void LogRest()
        {
            if (failed > MaxLogged)
            {
                LogMore(logger, failed - MaxLogged);
            }
        }
    }

    private static (long Building, SealPosition? Position) Parse(string? checkpoint)
    {
        var parts = (checkpoint ?? "").Split('/').Select(p => long.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : -1).ToList();
        return parts.Count == 3 && !parts.Contains(-1) ? (parts[0], new SealPosition(parts[1], parts[2])) : (0, null);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Entry {Number} of fiscal year {FiscalYear} of building {Building} ({Route}) fails the seal check: {Rule}.")]
    private static partial void LogFinding(ILogger logger, long number, string fiscalYear, long building, string? route, string rule);

    [LoggerMessage(Level = LogLevel.Error, Message = "The seal check found {Count} more problems in this run.")]
    private static partial void LogMore(ILogger logger, int count);
}
