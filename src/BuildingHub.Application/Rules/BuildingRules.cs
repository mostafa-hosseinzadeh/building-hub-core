using BuildingHub.Application.Audit;
using BuildingHub.Application.Buildings;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Errors;
using BuildingHub.Contracts.Rules;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.People;
using BuildingHub.Domain.Rules;
using Microsoft.EntityFrameworkCore;
using Proration = BuildingHub.Domain.Rules.Proration;
using RuleCategory = BuildingHub.Domain.Rules.RuleCategory;
using RuleSettings = BuildingHub.Domain.Rules.RuleSettings;
using SplitMethod = BuildingHub.Domain.Rules.SplitMethod;
using VacancyTreatment = BuildingHub.Domain.Rules.VacancyTreatment;

namespace BuildingHub.Application.Rules;

/// <summary>The building's rules and their versions (R-0006 FR-2 to FR-6): the manager's changes, and the rules in force
/// that every member reads.</summary>
public sealed class BuildingRules(IAppDb db, AuditLog audit, TimeProvider clock)
{
    private const string OverlapConstraint = "EX_RuleVersion_NoOverlap";
    private const string NumberIndex = "IX_RuleVersion_Number";

    /// <summary>Every rule with its versions, in the order they were added.</summary>
    public async Task<IReadOnlyList<RuleItem>> ListAsync(CancellationToken cancellationToken) => await ItemsAsync(null, cancellationToken);

    public async Task<Result<RuleItem>> GetAsync(long id, CancellationToken cancellationToken) =>
        (await ItemsAsync(id, cancellationToken)).SingleOrDefault() is { } rule ? rule : new DomainError(ErrorCodes.NotFound);

    /// <summary>The rules in force today with their history (FR-6), for every member. Of the decisions it tells who took
    /// them and when, no more (FR-1). A rule that has not started yet is left out.</summary>
    public async Task<RulesInForceResponse> InForceAsync(CancellationToken cancellationToken)
    {
        var today = await TodayAsync(cancellationToken);
        var decisions = await db.Decisions.AsNoTracking()
            .Select(d => new { d.Id, d.Source, d.DecisionDate })
            .ToDictionaryAsync(d => d.Id, d => new DecisionReference((Contracts.Rules.DecisionSource)(int)d.Source, d.DecisionDate), cancellationToken);
        var blocks = await ShownBlocks.ByIdAsync(db, cancellationToken);
        var rules = (await LoadAsync(null, cancellationToken)).ConvertAll(rule =>
        {
            var versions = rule.Versions.OrderBy(v => v.EffectiveFrom).ToList();
            return new MemberRule(
                rule.Id,
                rule.NameFa,
                rule.NameEn,
                (Contracts.Rules.RuleCategory)(int)rule.Category,
                Member(versions.Find(v => v.IsInForceOn(today))),
                Member(versions.Find(v => v.EffectiveFrom > today)),
                [.. versions.Where(v => v.EffectiveTo < today).Reverse().Select(v => Member(v)!)],
                blocks.Find(rule.BlockId));
        });
        return new RulesInForceResponse(today, [.. rules.Where(r => r.Current is not null)], [.. rules.Where(r => r.Current is null && r.Earlier.Count > 0)]);

        MemberRuleVersion? Member(RuleVersion? version) => version is null
            ? null
            : new MemberRuleVersion(version.Number, version.EffectiveFrom, version.EffectiveTo, version.TextFa, version.TextEn, decisions[version.DecisionId]);
    }

    public async Task<Result<RuleItem>> AddAsync(AddRuleRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.Version is null)
        {
            return new DomainError(TextRules.Required, "version");
        }

        var saved = await SaveAsync(
            async token =>
            {
                var created = Rule.Create(input.NameFa, input.NameEn, (RuleCategory)(int)input.Category, Input(input.Version), input.BlockId);
                IReadOnlyList<DomainError> errors = [.. created.Errors, .. await CheckDecisionAsync(input.Version.DecisionId, "version.decisionId", token)];
                if (input.BlockId is { } blockId && !await db.Blocks.AnyAsync(b => b.Id == blockId, token))
                {
                    errors = [.. errors, new DomainError(PeopleErrors.UnknownReference, "blockId")];
                }

                if (errors.Count > 0)
                {
                    return Result.Failure<long>(errors);
                }

                var rule = created.Value;
                db.Rules.Add(rule);
                await db.SaveAsync(token);
                audit.Record("rules.rule_added", nameof(Rule), rule.Id, new { rule.NameFa, rule.NameEn, Category = rule.Category.ToString(), rule.BlockId, Version = Audited(rule.Versions.Single()) });
                await db.SaveAsync(token);
                return rule.Id;
            },
            cancellationToken);
        return await ReadAsync(saved, cancellationToken);
    }

    /// <summary>Adds a version, which ends the one before it on the day before it starts (AC-3).</summary>
    public async Task<Result<RuleItem>> AddVersionAsync(long ruleId, SaveRuleVersionRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var saved = await ChangeAsync(
            ruleId,
            async (rule, token) =>
            {
                var added = rule.AddVersion(Input(input));
                IReadOnlyList<DomainError> errors = [.. added.Errors, .. await CheckDecisionAsync(input.DecisionId, "decisionId", token)];
                if (errors.Count > 0)
                {
                    return errors;
                }

                await db.SaveAsync(token);
                audit.Record("rules.version_added", nameof(RuleVersion), added.Value.Id, new { RuleId = ruleId, Version = Audited(added.Value) });
                return [];
            },
            cancellationToken);
        return await ReadAsync(saved, cancellationToken);
    }

    /// <summary>Changes a version that no issued charge follows (FR-5, AC-1).</summary>
    public async Task<Result<RuleItem>> UpdateVersionAsync(long ruleId, long versionId, SaveRuleVersionRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var saved = await ChangeAsync(
            ruleId,
            async (rule, token) =>
            {
                if (rule.Versions.SingleOrDefault(v => v.Id == versionId) is not { } version)
                {
                    return [new DomainError(ErrorCodes.NotFound)];
                }

                var before = Audited(version);
                var errors = rule.ChangeVersion(version, Input(input));
                if (!version.IsInUse)
                {
                    errors = [.. errors, .. await CheckDecisionAsync(input.DecisionId, "decisionId", token)];
                }

                if (errors.Count > 0)
                {
                    return errors;
                }

                audit.Record("rules.version_changed", nameof(RuleVersion), versionId, new { RuleId = ruleId, Before = before, After = Audited(version) });
                await db.SaveAsync(token);
                rule.CloseGaps();
                return [];
            },
            cancellationToken);
        return await ReadAsync(saved, cancellationToken);
    }

    /// <summary>Removes a version that no issued charge follows; the one before it runs on. The rule goes with its only
    /// version. Returns the rules that are left.</summary>
    public async Task<Result<IReadOnlyList<RuleItem>>> RemoveVersionAsync(long ruleId, long versionId, CancellationToken cancellationToken)
    {
        var saved = await ChangeAsync(
            ruleId,
            async (rule, token) =>
            {
                if (rule.Versions.SingleOrDefault(v => v.Id == versionId) is not { } version)
                {
                    return [new DomainError(ErrorCodes.NotFound)];
                }

                var errors = rule.RemoveVersion(version);
                if (errors.Count > 0)
                {
                    return errors;
                }

                db.RuleVersions.Remove(version);
                if (rule.Versions.Count == 0)
                {
                    // No issued charge follows it, but a draft or a recurring charge may.
                    if (await db.ChargeLines.AnyAsync(l => l.RuleId == ruleId, token))
                    {
                        return [new DomainError(RuleErrors.RuleInUse)];
                    }

                    db.Rules.Remove(rule);
                }

                audit.Record(
                    "rules.version_removed", nameof(RuleVersion), versionId, new { RuleId = ruleId, rule.NameFa, RuleRemoved = rule.Versions.Count == 0, Version = Audited(version) });
                await db.SaveAsync(token);
                rule.CloseGaps();
                return [];
            },
            cancellationToken);
        return saved.IsSuccess ? Result.Success(await ListAsync(cancellationToken)) : Result.Failure<IReadOnlyList<RuleItem>>(saved.Errors);
    }

    /// <summary>Ends a rule without a replacement (FR-4).</summary>
    public async Task<Result<RuleItem>> EndAsync(long ruleId, EndRuleRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var saved = await ChangeAsync(
            ruleId,
            async (rule, token) =>
            {
                IReadOnlyList<DomainError> errors = [.. rule.End(input.LastDay, input.DecisionId), .. await CheckDecisionAsync(input.DecisionId, "decisionId", token)];
                if (errors.Count == 0)
                {
                    audit.Record("rules.rule_ended", nameof(Rule), ruleId, new { rule.NameFa, input.LastDay, input.DecisionId });
                }

                return errors;
            },
            cancellationToken);
        return await ReadAsync(saved, cancellationToken);
    }

    private Task<Result<long>> ChangeAsync(
        long ruleId, Func<Rule, CancellationToken, Task<IReadOnlyList<DomainError>>> change, CancellationToken cancellationToken) => SaveAsync(
        async token =>
        {
            if (await db.Rules.Include(r => r.Versions).SingleOrDefaultAsync(r => r.Id == ruleId, token) is not { } rule)
            {
                return new DomainError(ErrorCodes.NotFound);
            }

            var errors = await change(rule, token);
            if (errors.Count > 0)
            {
                return Result.Failure<long>(errors);
            }

            await db.SaveAsync(token);
            return ruleId;
        },
        cancellationToken);

    private async Task<Result<long>> SaveAsync(Func<CancellationToken, Task<Result<long>>> work, CancellationToken cancellationToken)
    {
        try
        {
            return await db.InTransactionAsync(work, cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new DomainError(ErrorCodes.Conflict);
        }
        catch (DbUpdateException e) when (db.IsUniqueViolation(e, NumberIndex) || db.IsOverlapViolation(e, OverlapConstraint))
        {
            // Someone else changed the rule's versions at the same moment.
            return new DomainError(ErrorCodes.Conflict);
        }
    }

    private async Task<Result<RuleItem>> ReadAsync(Result<long> saved, CancellationToken cancellationToken) =>
        saved.IsSuccess ? await GetAsync(saved.Value, cancellationToken) : Result.Failure<RuleItem>(saved.Errors);

    private async Task<IReadOnlyList<DomainError>> CheckDecisionAsync(long id, string field, CancellationToken token) =>
        await db.Decisions.AnyAsync(d => d.Id == id, token) ? [] : [new DomainError(PeopleErrors.UnknownReference, field)];

    private Task<List<Rule>> LoadAsync(long? id, CancellationToken cancellationToken) =>
        db.Rules.AsNoTracking().Include(r => r.Versions).Where(r => id == null || r.Id == id).OrderBy(r => r.Id).ToListAsync(cancellationToken);

    private async Task<List<RuleItem>> ItemsAsync(long? id, CancellationToken cancellationToken)
    {
        var rules = await LoadAsync(id, cancellationToken);
        var today = await TodayAsync(cancellationToken);
        var decisions = await db.Decisions.AsNoTracking()
            .Select(d => new { d.Id, d.DecisionDate, d.Source, d.Title })
            .ToDictionaryAsync(d => d.Id, d => new RuleDecision(d.Id, d.DecisionDate, (Contracts.Rules.DecisionSource)(int)d.Source, d.Title), cancellationToken);
        var blocks = await ShownBlocks.ByIdAsync(db, cancellationToken);
        return rules.ConvertAll(r => new RuleItem(
            r.Id,
            r.NameFa,
            r.NameEn,
            (Contracts.Rules.RuleCategory)(int)r.Category,
            [.. r.Versions.OrderByDescending(v => v.EffectiveFrom).Select(v => new RuleVersionItem(
                v.Id,
                v.Number,
                v.EffectiveFrom > today ? RuleVersionState.Upcoming : v.IsInForceOn(today) ? RuleVersionState.InForce : RuleVersionState.Ended,
                v.EffectiveFrom,
                v.EffectiveTo,
                v.DecidedTo,
                v.TextFa,
                v.TextEn,
                Settings(v.Settings),
                decisions[v.DecisionId],
                v.EndDecisionId is { } end ? decisions[end] : null,
                v.InUseThrough))],
            blocks.Find(r.BlockId)));
    }

    private async Task<DateOnly> TodayAsync(CancellationToken token) =>
        (await db.Buildings.AsNoTracking().SingleAsync(token)).DateOf(clock.GetUtcNow());

    private static RuleVersionInput Input(SaveRuleVersionRequest input) => new(
        input.DecisionId,
        input.EffectiveFrom,
        input.EffectiveTo,
        input.TextFa,
        input.TextEn,
        Settings(input.Settings));

    internal static RuleSettings? Settings(Contracts.Rules.RuleSettings? settings) => settings is null
        ? null
        : new RuleSettings(
            (SplitMethod)(int)settings.SplitMethod,
            (VacancyTreatment)(int)settings.Vacancy,
            settings.VacancyPercent,
            (Proration)(int)settings.Proration,
            settings.RoundingUnit,
            settings.BufferPercent);

    internal static Contracts.Rules.RuleSettings? Settings(RuleSettings? settings) => settings is null
        ? null
        : new Contracts.Rules.RuleSettings(
            (Contracts.Rules.SplitMethod)(int)settings.SplitMethod,
            (Contracts.Rules.VacancyTreatment)(int)settings.Vacancy,
            settings.VacancyPercent,
            (Contracts.Rules.Proration)(int)settings.Proration,
            settings.RoundingUnit,
            settings.BufferPercent);

    private static object Audited(RuleVersion version) => new
    {
        version.Number,
        version.DecisionId,
        version.EffectiveFrom,
        version.EffectiveTo,
        version.TextFa,
        version.TextEn,
        Settings = Settings(version.Settings),
    };
}
