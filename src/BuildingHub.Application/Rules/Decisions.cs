using BuildingHub.Application.Access;
using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Application.Files;
using BuildingHub.Contracts.Errors;
using BuildingHub.Contracts.Rules;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Rules;
using Microsoft.EntityFrameworkCore;
using DecisionSource = BuildingHub.Domain.Rules.DecisionSource;

namespace BuildingHub.Application.Rules;

/// <summary>The decisions of the building meeting and the manager, with their files (R-0006 FR-1).</summary>
public sealed class Decisions(IAppDb db, StoredFiles files, IUserAccounts users, AuditLog audit, TimeProvider clock)
{
    /// <summary>Every decision, the latest first; a building has a few in a year.</summary>
    public async Task<IReadOnlyList<DecisionItem>> ListAsync(CancellationToken cancellationToken)
    {
        var rows = await db.Decisions.AsNoTracking()
            .OrderByDescending(d => d.DecisionDate).ThenByDescending(d => d.Id)
            .Select(d => new
            {
                d.Id,
                d.DecisionDate,
                d.Source,
                d.Title,
                Files = db.DecisionFiles.Count(f => f.DecisionId == d.Id),
                Rules = db.RuleVersions.Where(v => v.DecisionId == d.Id || v.EndDecisionId == d.Id).Select(v => v.RuleId).Distinct().Count(),
            })
            .ToListAsync(cancellationToken);
        return [.. rows.Select(r => new DecisionItem(r.Id, r.DecisionDate, (Contracts.Rules.DecisionSource)(int)r.Source, r.Title, r.Files, r.Rules))];
    }

    public async Task<Result<DecisionDetails>> GetAsync(long id, CancellationToken cancellationToken)
    {
        if (await db.Decisions.AsNoTracking().SingleOrDefaultAsync(d => d.Id == id, cancellationToken) is not { } decision)
        {
            return new DomainError(ErrorCodes.NotFound);
        }

        var fileIds = await db.DecisionFiles.AsNoTracking().Where(f => f.DecisionId == id).OrderBy(f => f.FileId).Select(f => f.FileId).ToListAsync(cancellationToken);
        var items = await files.ItemsAsync(fileIds.Select(f => (long?)f), cancellationToken);
        var versions = await db.RuleVersions.AsNoTracking().Where(v => v.DecisionId == id || v.EndDecisionId == id)
            .Join(db.Rules, v => v.RuleId, r => r.Id, (v, r) => new { v.RuleId, r.NameFa, r.NameEn, v.Id, v.Number, v.DecisionId, v.EndDecisionId, v.InUseThrough })
            .OrderBy(v => v.RuleId).ThenBy(v => v.Number)
            .ToListAsync(cancellationToken);

        // A decision may enact one version of a rule and end the rule with another, or with the same one.
        var enacted = versions.Where(v => v.DecisionId == id).Select(v => new DecisionRule(v.RuleId, v.NameFa, v.NameEn, v.Id, v.Number, false));
        var ended = versions.Where(v => v.EndDecisionId == id).Select(v => new DecisionRule(v.RuleId, v.NameFa, v.NameEn, v.Id, v.Number, true));
        var recordedBy = decision.CreatedBy is { } userId ? (await users.FindAsync(userId, cancellationToken))?.DisplayName : null;
        return new DecisionDetails(
            decision.Id,
            decision.DecisionDate,
            (Contracts.Rules.DecisionSource)(int)decision.Source,
            decision.Title,
            decision.Notes,
            recordedBy,
            decision.CreatedAt,
            versions.Exists(v => v.DecisionId == id && v.InUseThrough is not null),
            [.. fileIds.Select(f => items[f])],
            [.. enacted, .. ended]);
    }

    /// <summary>Records a decision and gives it the manager's uploads.</summary>
    public async Task<Result<DecisionDetails>> RecordAsync(RecordDecisionRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return await SaveAsync(
            async token =>
            {
                var recorded = Decision.Record(input.DecisionDate, (DecisionSource)(int)input.Source, input.Title, input.Notes, await TodayAsync(token));
                if (!recorded.IsSuccess)
                {
                    return Result.Failure<long>(recorded.Errors);
                }

                var decision = recorded.Value;
                db.Decisions.Add(decision);
                await db.SaveAsync(token);
                var linked = await LinkAsync(decision.Id, input.FileIds, 0, token);
                if (!linked.IsSuccess)
                {
                    return Result.Failure<long>(linked.Errors);
                }

                audit.Record("rules.decision_recorded", nameof(Decision), decision.Id, new { Decision = Audited(decision), FileIds = linked.Value });
                await db.SaveAsync(token);
                return decision.Id;
            },
            cancellationToken);
    }

    /// <summary>Corrects a decision while no issued charge follows one of its rule versions.</summary>
    public async Task<Result<DecisionDetails>> UpdateAsync(long id, UpdateDecisionRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return await SaveAsync(
            async token =>
            {
                if (await db.Decisions.SingleOrDefaultAsync(d => d.Id == id, token) is not { } decision)
                {
                    return new DomainError(ErrorCodes.NotFound);
                }

                if (await db.RuleVersions.AnyAsync(v => v.DecisionId == id && v.InUseThrough != null, token))
                {
                    return new DomainError(RuleErrors.DecisionInUse);
                }

                var (before, notes) = (Audited(decision), decision.Notes);
                var errors = decision.Change(input.DecisionDate, (DecisionSource)(int)input.Source, input.Title, input.Notes, await TodayAsync(token));
                if (errors.Count > 0)
                {
                    return Result.Failure<long>(errors);
                }

                audit.Record("rules.decision_changed", nameof(Decision), id, new { Before = before, After = Audited(decision), NotesChanged = notes != decision.Notes });
                await db.SaveAsync(token);
                return id;
            },
            cancellationToken);
    }

    /// <summary>Adds the manager's uploads to a decision, also to one in use (FR-1).</summary>
    public async Task<Result<DecisionDetails>> AddFilesAsync(long id, AddDecisionFilesRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.FileIds is not { Count: > 0 })
        {
            return new DomainError(TextRules.Required, "fileIds");
        }

        return await SaveAsync(
            async token =>
            {
                if (!await db.Decisions.AnyAsync(d => d.Id == id, token))
                {
                    return new DomainError(ErrorCodes.NotFound);
                }

                var linked = await LinkAsync(id, input.FileIds, await db.DecisionFiles.CountAsync(f => f.DecisionId == id, token), token);
                if (!linked.IsSuccess)
                {
                    return Result.Failure<long>(linked.Errors);
                }

                audit.Record("rules.decision_files_added", nameof(Decision), id, new { FileIds = linked.Value });
                await db.SaveAsync(token);
                return id;
            },
            cancellationToken);
    }

    private async Task<Result<DecisionDetails>> SaveAsync(Func<CancellationToken, Task<Result<long>>> work, CancellationToken cancellationToken)
    {
        try
        {
            var saved = await db.InTransactionAsync(work, cancellationToken);
            return saved.IsSuccess ? await GetAsync(saved.Value, cancellationToken) : Result.Failure<DecisionDetails>(saved.Errors);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new DomainError(ErrorCodes.Conflict);
        }
    }

    private async Task<Result<IReadOnlyList<long>>> LinkAsync(long decisionId, IReadOnlyList<long>? fileIds, int existing, CancellationToken token)
    {
        var linked = await files.LinkAsync(fileIds, "fileIds", DecisionFile.MaxPerDecision - existing, imagesOnly: false, token);
        if (!linked.IsSuccess)
        {
            return Result.Failure<IReadOnlyList<long>>(linked.Errors);
        }

        db.DecisionFiles.AddRange(linked.Value.Select(f => DecisionFile.Of(decisionId, f.Id)));
        return Result.Success<IReadOnlyList<long>>([.. linked.Value.Select(f => f.Id)]);
    }

    private async Task<DateOnly> TodayAsync(CancellationToken token) =>
        (await db.Buildings.AsNoTracking().SingleAsync(token)).DateOf(clock.GetUtcNow());

    /// <summary>The notes stay out: they may name people.</summary>
    private static object Audited(Decision decision) =>
        new { Date = decision.DecisionDate, Source = decision.Source.ToString(), decision.Title };
}
