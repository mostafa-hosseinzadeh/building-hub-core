using BuildingHub.Application.Common;
using BuildingHub.Application.Jobs;
using BuildingHub.Application.Ledger;
using BuildingHub.Application.Tenancy;
using BuildingHub.Infrastructure.Persistence;
using BuildingHub.Infrastructure.Security;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using static BuildingHub.Integration.Tests.Ledger.LedgerData;

namespace BuildingHub.Integration.Tests.Ledger;

/// <summary>The signed copies of posted entries and their nightly check (R-0030, ADR 0025). The tests change rows as someone
/// who holds the database but not the key would: with the triggers off.</summary>
public sealed class LedgerSealTests(DatabaseFixture database) : IAsyncLifetime
{
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private readonly DirectoryInfo _logs = Directory.CreateTempSubdirectory("buildinghub-logs-");
    private AppHost _host = null!;
    private ApiClient _manager = null!;

    public async ValueTask InitializeAsync()
    {
        _host = await StartAsync(database, settings: new Dictionary<string, string?> { ["Logging:File:Path"] = _logs.FullName });
        _manager = await ManagerAsync(_host);
        foreach (var rials in new[] { 1_100, 1_200, 1_300 })
        {
            await PostAsync(_manager, Expense(Today, rials, reason: "نظافت \"راه‌پله\""));
        }
    }

    public async ValueTask DisposeAsync()
    {
        _manager.Dispose();
        await _host.DisposeAsync();
        _logs.Delete(recursive: true);
    }

    [Fact]
    public async Task Every_posted_entry_has_a_copy_chained_to_the_one_before_within_its_year()
    {
        await PostAsync(_manager, Expense(First1404, 500));

        var seals = await _host.WithDbAsync(db => db.EntrySeals.AsNoTracking().OrderBy(s => s.FiscalYearId).ThenBy(s => s.Number).ToListAsync(_token));

        Assert.Equal(4, seals.Count);
        foreach (var year in seals.GroupBy(s => s.FiscalYearId))
        {
            Assert.Equal([null, .. year.SkipLast(1).Select(s => s.Signature)], year.Select(s => s.PreviousSignature));
        }

        Assert.Contains("نظافت", seals[0].Content + seals[^1].Content, StringComparison.Ordinal);
        Assert.Equal((4, 0), await RunJobAsync([]));
    }

    [Fact]
    [Trait("AC", "R-0030.AC-1")]
    public async Task A_changed_amount_is_reported_with_the_building_the_year_and_the_number()
    {
        await TamperAsync("""UPDATE "Ledger"."JournalLine" SET "Debit" = "Debit" * 10, "Credit" = "Credit" * 10 WHERE "Debit" = 1200 OR "Credit" = 1200""");

        await AssertReportedAsync("Entry 2 of fiscal year 1405 of building {0} (sample-tower) fails the seal check: entry_changed.");
    }

    [Theory]
    [InlineData("""UPDATE "Ledger"."JournalEntry" SET "Description" = 'Other' WHERE "Number" = 2""")]
    [InlineData("""UPDATE "Ledger"."JournalEntry" SET "PostedByUserId" = NULL WHERE "Number" = 2""")]
    [InlineData("""DELETE FROM "Ledger"."JournalLine" WHERE "Debit" = 1200 OR "Credit" = 1200""")]
    public async Task Any_other_change_of_an_entry_is_reported(string sql)
    {
        await TamperAsync(sql);

        await AssertReportedAsync("Entry 2 of fiscal year 1405 of building {0} (sample-tower) fails the seal check: entry_changed.");
    }

    [Fact]
    [Trait("AC", "R-0030.AC-2")]
    public async Task An_entry_deleted_with_its_copy_from_the_middle_leaves_a_gap_that_is_reported()
    {
        await DeleteEntryAsync(2);

        await AssertReportedAsync("Entry 2 of fiscal year 1405 of building {0} (sample-tower) fails the seal check: number_gap.");
    }

    [Fact]
    [Trait("AC", "R-0030.AC-3")]
    public async Task A_copy_changed_together_with_its_entry_does_not_verify()
    {
        await TamperAsync(
            """UPDATE "Ledger"."JournalLine" SET "Debit" = "Debit" * 10, "Credit" = "Credit" * 10 WHERE "Debit" = 1200 OR "Credit" = 1200""",
            """UPDATE "Ledger"."EntrySeal" SET "Content" = REPLACE("Content", ':1200,', ':12000,') WHERE "Number" = 2""");

        await AssertReportedAsync("Entry 2 of fiscal year 1405 of building {0} (sample-tower) fails the seal check: signature_broken.");
    }

    [Fact]
    public async Task A_deleted_copy_is_reported_and_posting_goes_on()
    {
        await TamperAsync("""DELETE FROM "Ledger"."EntrySeal" WHERE "Number" = 3""");
        await PostAsync(_manager, Expense(Today, 1_400));

        await AssertReportedAsync("Entry 3 of fiscal year 1405 of building {0} (sample-tower) fails the seal check: seal_missing.");
    }

    [Fact]
    public async Task An_entry_removed_from_the_end_with_its_copy_and_the_counter_is_reported_until_someone_looks()
    {
        Assert.Equal((3, 0), await RunJobAsync([]));
        await DeleteEntryAsync(3);
        await TamperAsync("""UPDATE "Ledger"."EntryNumberCounter" SET "NextNumber" = 3 WHERE "NextNumber" = 4""");

        const string Expected = "Entry 3 of fiscal year 1405 of building {0} (sample-tower) fails the seal check: end_removed.";
        await AssertReportedAsync(Expected);

        // A new entry with the same number does not hide it.
        await PostAsync(_manager, Expense(Today, 1_300));
        await AssertReportedAsync(Expected);
    }

    [Fact]
    [Trait("AC", "R-0030.AC-1")]
    public async Task A_check_that_stops_after_every_step_goes_on_from_its_checkpoint()
    {
        await PostAsync(_manager, Expense(First1404, 500));
        await TamperAsync("""UPDATE "Ledger"."JournalLine" SET "Debit" = 1, "Credit" = 0 WHERE "Debit" = 1300""");

        var messages = new List<string>();
        var (chunks, processed, checkpoint) = (0, 0, (string?)null);
        do
        {
            var result = await RunChunkAsync(messages, checkpoint, timeIsUp: true);
            (chunks, processed, checkpoint) = (chunks + 1, processed + result.Processed, result.Checkpoint);
        }
        while (checkpoint is not null);

        Assert.True(chunks > 1, $"{chunks} chunk");
        Assert.Equal(4, processed);
        Assert.Contains("Entry 3 of fiscal year 1405", Assert.Single(messages), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Entries_signed_with_an_earlier_key_verify_while_that_key_is_configured()
    {
        const string NewKey = "another-test-only-key-for-the-ledger";

        Assert.Empty(await RulesWithKeysAsync($"{NewKey},{ApiFactory.SealKey}"));
        Assert.Equal(["key_missing", "key_missing", "key_missing"], await RulesWithKeysAsync(NewKey));
    }

    [Fact]
    [Trait("AC", "R-0030.AC-4")]
    public async Task Without_a_key_the_application_does_not_start_in_production()
    {
        await using var factory = new ApiFactory(
            ApiFactory.UnreachableDatabase, new Dictionary<string, string?> { ["environment"] = "Production", ["Ledger:Seal:Keys"] = "" });

        var error = Assert.Throws<InvalidOperationException>(factory.CreateClient);

        Assert.Contains("Ledger__Seal__Keys", error.Message, StringComparison.Ordinal);
    }

    private async Task<List<string>> RulesWithKeysAsync(string keys)
    {
        await using var scope = _host.Factory.Services.CreateAsyncScope();
        await AppHost.EnterSampleBuildingAsync(scope.ServiceProvider);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection([new(LedgerSealKeys.Setting, keys)]).Build();
        var check = ActivatorUtilities.CreateInstance<LedgerSealCheck>(scope.ServiceProvider, new LedgerSealKeys(configuration));
        var rules = new List<string>();
        SealPosition? position = null;
        do
        {
            var step = await check.StepAsync(position, _token);
            rules.AddRange(step.Findings.Select(f => f.Rule));
            position = step.Next;
        }
        while (position is not null);
        return rules;
    }

    private Task<int> DeleteEntryAsync(long number) => TamperAsync(
        $"""DELETE FROM "Ledger"."EntrySeal" WHERE "Number" = {number}""",
        $"""DELETE FROM "Ledger"."JournalLine" WHERE "JournalEntryId" IN (SELECT "Id" FROM "Ledger"."JournalEntry" WHERE "Number" = {number})""",
        $"""DELETE FROM "Ledger"."JournalEntry" WHERE "Number" = {number}""");

    /// <summary>Runs <paramref name="statements"/> with the triggers of the journal off.</summary>
    private Task<int> TamperAsync(params string[] statements)
    {
        _host.LedgerTampered = true;
        return _host.WithDbAsync(async db =>
        {
            await SwitchAsync(db, "DISABLE");
            foreach (var statement in statements)
            {
                Assert.True(await db.Database.ExecuteSqlRawAsync(statement, _token) > 0, statement);
            }

            await SwitchAsync(db, "ENABLE");
            return statements.Length;
        });

        async Task SwitchAsync(BuildingHubDbContext db, string action)
        {
            foreach (var table in new[] { "JournalEntry", "JournalLine", "EntrySeal" })
            {
                await db.Database.ExecuteSqlRawAsync(
                    database.OnSqlServer ? $"""{action} TRIGGER ALL ON "Ledger"."{table}" """ : $"""ALTER TABLE "Ledger"."{table}" {action} TRIGGER USER""", _token);
            }
        }
    }

    /// <summary>Runs the whole job; it reports exactly <paramref name="expected"/>, where {0} stands for the building.</summary>
    private async Task AssertReportedAsync(string expected)
    {
        var messages = new List<string>();
        var (_, failed) = await RunJobAsync(messages);
        var building = await _host.WithDbAsync(db => db.Tenants.Select(t => t.Id).SingleAsync(_token));
        Assert.Equal([expected.Replace("{0}", $"{building}", StringComparison.Ordinal)], messages);
        Assert.Equal(1, failed);
    }

    private async Task<(int Processed, int Failed)> RunJobAsync(List<string> messages)
    {
        var result = await RunChunkAsync(messages, null, timeIsUp: false);
        Assert.Null(result.Checkpoint);
        return (result.Processed, result.Failed);
    }

    private async Task<JobChunkResult> RunChunkAsync(List<string> messages, string? checkpoint, bool timeIsUp)
    {
        await using var scope = _host.Factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var job = new LedgerSealJob(
            services.GetRequiredService<IAppDb>(), services.GetRequiredService<TenantScope>(), services.GetRequiredService<LedgerSealCheck>(), new ErrorList(messages));
        var now = _host.Clock.GetUtcNow();
        return await job.RunChunkAsync(new JobContext(checkpoint, timeIsUp ? now : now.AddMinutes(1), _host.Clock, _token));
    }

    private sealed class ErrorList(List<string> messages) : ILogger<LedgerSealJob>
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Assert.Equal(LogLevel.Error, logLevel);
            messages.Add(formatter(state, exception));
        }
    }
}
