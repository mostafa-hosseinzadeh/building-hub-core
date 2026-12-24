using BuildingHub.Application.Ledger;
using BuildingHub.Application.Tenancy;
using BuildingHub.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingHub.Integration.Tests.Infrastructure;

/// <summary>The API on its own migrated database, with a clock tests can move.</summary>
public sealed class AppHost : IAsyncDisposable
{
    private AppHost(ApiFactory factory, TestClock clock)
    {
        Factory = factory;
        Clock = clock;
    }

    public ApiFactory Factory { get; }

    public TestClock Clock { get; }

    /// <summary>Set by a test that changes the ledger around the application for good; its ledger is then not checked at
    /// the end.</summary>
    public bool LedgerTampered { get; set; }

    /// <summary>Starts the API; <paramref name="settings"/> and <paramref name="services"/> add to the test defaults.</summary>
    public static async Task<AppHost> StartAsync(
        DatabaseFixture database,
        IReadOnlyDictionary<string, string?>? settings = null,
        Action<IServiceCollection>? services = null)
    {
        ArgumentNullException.ThrowIfNull(database);
        var clock = new TestClock();
        var all = database.Settings();
        all["RateLimiting:SensitivePermitsPerMinute"] = "1000";
        foreach (var (key, value) in settings ?? new Dictionary<string, string?>())
        {
            all[key] = value;
        }

        var factory = new ApiFactory(
            await database.CreateMigratedDatabaseAsync(),
            all,
            collection =>
            {
                collection.AddSingleton<TimeProvider>(clock);
                services?.Invoke(collection);
            });
        return new AppHost(factory, clock);
    }

    /// <summary>A new browser-like client: HTTPS (the cookies are Secure), its own cookie jar. It follows redirects
    /// unless <paramref name="followRedirects"/> is false.</summary>
    public ApiClient CreateClient(bool followRedirects = true) =>
        new(Factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true,
            AllowAutoRedirect = followRedirects,
        }));

    /// <summary>Runs <paramref name="work"/> with a database context of the app, in the building of
    /// <see cref="Access.SetupData"/> once it exists (ADR 0020): its rows and its audit chain. Platform rows, such as
    /// the platform's audit chain, need <c>IgnoreQueryFilters</c>.</summary>
    public async Task<T> WithDbAsync<T>(Func<BuildingHubDbContext, Task<T>> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        await using var scope = Factory.Services.CreateAsyncScope();
        await EnterSampleBuildingAsync(scope.ServiceProvider, required: false);
        return await work(scope.ServiceProvider.GetRequiredService<BuildingHubDbContext>());
    }

    /// <summary>Enters the building of <see cref="Access.SetupData"/> in this scope, as a request to its route would.</summary>
    public static async Task EnterSampleBuildingAsync(IServiceProvider services, bool required = true)
    {
        ArgumentNullException.ThrowIfNull(services);
        var db = services.GetRequiredService<BuildingHubDbContext>();
        var tenant = await db.Tenants.AsNoTracking().Where(t => t.Route == Access.SetupData.Route).Select(t => (long?)t.Id).SingleOrDefaultAsync();
        if (tenant is { } id)
        {
            services.GetRequiredService<TenantScope>().Enter(id, Access.SetupData.Route);
        }
        else if (required)
        {
            throw new InvalidOperationException("Run the setup first: there is no sample building.");
        }
    }

    /// <summary>Stops the API, after the checks of the nightly consistency and seal jobs on every building's ledger (R-0007
    /// NFR-1, R-0030 FR-3), whatever the tests of the class did.</summary>
    public async ValueTask DisposeAsync()
    {
        var findings = new List<string>();
        if (!LedgerTampered)
        {
            await using var scope = Factory.Services.CreateAsyncScope();
            var tenant = scope.ServiceProvider.GetRequiredService<TenantScope>();
            var consistency = scope.ServiceProvider.GetRequiredService<LedgerConsistency>();
            var seals = scope.ServiceProvider.GetRequiredService<LedgerSealCheck>();
            foreach (var building in await scope.ServiceProvider.GetRequiredService<BuildingHubDbContext>().Tenants.Select(t => t.Id).ToListAsync())
            {
                using (tenant.Visit(building))
                {
                    findings.AddRange((await consistency.CheckAsync(CancellationToken.None)).Select(f => $"building {building}: {f}"));
                    SealPosition? position = null;
                    do
                    {
                        var step = await seals.StepAsync(position, CancellationToken.None);
                        findings.AddRange(step.Findings.Select(f => $"building {building}: {f}"));
                        position = step.Next;
                    }
                    while (position is not null);
                }
            }
        }

        await Factory.DisposeAsync();
        Assert.Empty(findings);
    }
}

public sealed class TestClock : TimeProvider
{
    private DateTimeOffset _now = DateTimeOffset.UtcNow;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}
