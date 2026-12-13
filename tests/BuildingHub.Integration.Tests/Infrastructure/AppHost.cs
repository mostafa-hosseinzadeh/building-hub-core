using BuildingHub.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingHub.Integration.Tests.Infrastructure;

/// <summary>The API on its own migrated database, with a fixed setup code and a clock tests can move.</summary>
public sealed class AppHost : IAsyncDisposable
{
    public const string SetupCode = "TESTSETUP234";

    private AppHost(ApiFactory factory, TestClock clock)
    {
        Factory = factory;
        Clock = clock;
    }

    public ApiFactory Factory { get; }

    public TestClock Clock { get; }

    public static async Task<AppHost> StartAsync(PostgresFixture postgres)
    {
        ArgumentNullException.ThrowIfNull(postgres);
        var clock = new TestClock();
        var factory = new ApiFactory(
            await postgres.CreateMigratedDatabaseAsync(),
            new Dictionary<string, string?>
            {
                ["Setup:Code"] = SetupCode,
                ["RateLimiting:SensitivePermitsPerMinute"] = "1000",
            },
            services => services.AddSingleton<TimeProvider>(clock));
        return new AppHost(factory, clock);
    }

    /// <summary>A new browser-like client: HTTPS (the cookies are Secure), its own cookie jar.</summary>
    public ApiClient CreateClient() =>
        new(Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true }));

    /// <summary>Runs <paramref name="work"/> with a database context of the app.</summary>
    public async Task<T> WithDbAsync<T>(Func<BuildingHubDbContext, Task<T>> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        await using var scope = Factory.Services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<BuildingHubDbContext>());
    }

    public ValueTask DisposeAsync() => Factory.DisposeAsync();
}

public sealed class TestClock : TimeProvider
{
    private DateTimeOffset _now = DateTimeOffset.UtcNow;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}
