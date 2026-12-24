using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingHub.Integration.Tests.Infrastructure;

/// <summary>
/// The real API host in the <c>Testing</c> environment. <see cref="TestOnlyPaths"/> are served by a middleware placed
/// after the endpoints, so they exercise the real error pipeline without adding endpoints to the product.
/// </summary>
public sealed class ApiFactory(
    string connectionString,
    IReadOnlyDictionary<string, string?>? settings = null,
    Action<IServiceCollection>? services = null)
    : WebApplicationFactory<Program>
{
    /// <summary>A database address that refuses connections at once.</summary>
    public const string UnreachableDatabase = "Host=127.0.0.1;Port=1;Database=None;Username=none;Password=none;Timeout=2";

    /// <summary>The key that signs posted entries in tests.</summary>
    public const string SealKey = "test-only-key-for-sealing-the-ledger";

    /// <summary>The host's own file storage, deleted with it.</summary>
    public string FilesPath { get; } = Path.Combine(Path.GetTempPath(), "buildinghub-tests", Guid.NewGuid().ToString("N"));

    public static class TestOnlyPaths
    {
        public const string Throw = "/api/buildinghub/v1/test-only/throw";
        public const string BadRequest = "/api/buildinghub/v1/test-only/bad-request";
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:BuildingHub", connectionString);
        // Tests send the bot's outbox themselves (Outbox.SendDueAsync).
        builder.UseSetting("Messaging:OutboxIntervalSeconds", "0");
        builder.UseSetting("Jobs:Mode", "Manual");
        builder.UseSetting("FileStorage:LocalPath", FilesPath);
        builder.UseSetting("Ledger:Seal:Keys", SealKey);
        builder.UseSetting("Jobs:CatchUpSeconds", "0");
        foreach (var (key, value) in settings ?? new Dictionary<string, string?>())
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureServices(collection =>
        {
            collection.AddTransient<IStartupFilter, TestOnlyEndpointsFilter>();
            services?.Invoke(collection);
        });
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        if (Directory.Exists(FilesPath))
        {
            Directory.Delete(FilesPath, recursive: true);
        }
    }

    private sealed class TestOnlyEndpointsFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            next(app);
            app.Use(async (context, nextMiddleware) =>
            {
                if (context.Request.Path == TestOnlyPaths.Throw)
                {
                    throw new InvalidOperationException("secret internal detail");
                }

                if (context.Request.Path == TestOnlyPaths.BadRequest)
                {
                    context.Response.StatusCode = 400;
                    return;
                }

                await nextMiddleware(context);
            });
        };
    }
}
