using System.Collections.Concurrent;
using System.Net;
using BuildingHub.Application.Common;
using BuildingHub.Application.Messaging;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace BuildingHub.Infrastructure.Messaging;

/// <summary>The bot's secrets, encrypted with the application's Data Protection keys (stored in the database with the
/// other keys, see docs/security/README.md).</summary>
internal sealed class DataProtectionBotSecrets(IDataProtectionProvider provider) : IBotSecrets
{
    private readonly IDataProtector _protector = provider.CreateProtector("BuildingHub.Messaging.BotSecrets.v1");

    public string Protect(string value) => _protector.Protect(value);

    public string? Unprotect(string? protectedValue)
    {
        if (protectedValue is null)
        {
            return null;
        }

        try
        {
            return _protector.Unprotect(protectedValue);
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return null;
        }
    }
}

/// <summary><c>App:PublicBaseUrl</c> and <c>Messaging:Polling</c>.</summary>
internal sealed class SiteLinks(IConfiguration configuration) : ISiteLinks
{
    public Uri? PublicBaseUrl =>
        Uri.TryCreate(configuration["App:PublicBaseUrl"], UriKind.Absolute, out var url) && (url.Scheme == Uri.UriSchemeHttps || url.Scheme == Uri.UriSchemeHttp)
            ? new Uri(url.AbsoluteUri.EndsWith('/') ? url.AbsoluteUri : url.AbsoluteUri + "/")
            : null;

    public bool Polling => configuration.GetValue("Messaging:Polling", false);
}

/// <summary>One <see cref="HttpClient"/> per proxy, kept for the process: the proxy can change while it runs.</summary>
public sealed class BotHttpClients : IDisposable
{
    /// <summary>Longer than the longest poll.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(75);

    private readonly ConcurrentDictionary<string, HttpClient> _clients = new(StringComparer.Ordinal);

    public HttpClient For(string? proxy) => _clients.GetOrAdd(proxy ?? "", key => new HttpClient(
        new SocketsHttpHandler
        {
            Proxy = key.Length == 0 ? null : new WebProxy(new Uri(key)),
            UseProxy = key.Length > 0,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        })
    {
        Timeout = Timeout,
    });

    public void Dispose()
    {
        foreach (var client in _clients.Values)
        {
            client.Dispose();
        }
    }
}

/// <summary>Sends the outbox every few seconds (ADR 0018). <c>Messaging:OutboxIntervalSeconds</c> 0 turns it off
/// (tests send it themselves).</summary>
internal sealed partial class OutboxWorker(IServiceScopeFactory scopes, IConfiguration configuration, ILogger<OutboxWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var seconds = configuration.GetValue("Messaging:OutboxIntervalSeconds", 5);
        if (seconds <= 0)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                int tried;
                do
                {
                    await using var scope = scopes.CreateAsyncScope();
                    tried = await scope.ServiceProvider.GetRequiredService<Outbox>().SendDueAsync(stoppingToken);
                }
                while (tried == Outbox.BatchSize);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                LogFailed(logger, e);
            }

            await Task.Delay(TimeSpan.FromSeconds(seconds), stoppingToken);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Sending the bot outbox failed.")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}

/// <summary>
/// Long polling for the platform bot, only with <c>Messaging:Polling</c> (the container profile, development; ADR
/// 0018). Each update is handled in its own scope, as a webhook call would be; the offset confirms handled updates to
/// the messenger, and the de-duplication table covers a restart.
/// </summary>
internal sealed partial class PollingWorker(IServiceScopeFactory scopes, ISiteLinks site, ILogger<PollingWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(50);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!site.Polling)
        {
            return;
        }

        long offset = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                IMessengerChannel? channel;
                ChannelResult<IReadOnlyList<RawUpdate>>? polled = null;
                await using (var scope = scopes.CreateAsyncScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<IAppDb>();
                    var settings = await db.PlatformSettings.AsNoTracking().Select(s => new { s.BotMessenger, s.BotTokenProtected }).SingleAsync(stoppingToken);
                    channel = settings.BotTokenProtected is null ? null : scope.ServiceProvider.GetRequiredService<MessengerChannels>().For(settings.BotMessenger);
                    if (channel is not null)
                    {
                        polled = await channel.GetUpdatesAsync(offset, Wait, stoppingToken);
                    }
                }

                if (channel is null || polled is null || !polled.Ok)
                {
                    if (polled is { Ok: false })
                    {
                        LogPollFailed(logger, polled.Error ?? "");
                    }

                    await Task.Delay(polled?.RetryAfter ?? TimeSpan.FromSeconds(15), stoppingToken);
                    continue;
                }

                foreach (var raw in polled.Value!)
                {
                    offset = Math.Max(offset, raw.UpdateId + 1);
                    await HandleAsync(channel.Messenger, raw, stoppingToken);
                }
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                LogFailed(logger, e);
                await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);
            }
        }
    }

    private async Task HandleAsync(Domain.Platform.Messenger messenger, RawUpdate raw, CancellationToken stoppingToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var channel = scope.ServiceProvider.GetRequiredService<MessengerChannels>().For(messenger)!;
        if (channel.Parse(raw.Json) is { } update)
        {
            try
            {
                await scope.ServiceProvider.GetRequiredService<PlatformBot>().HandleAsync(messenger, update, stoppingToken);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                LogFailed(logger, e);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Polling the bot failed: {Error}")]
    private static partial void LogPollFailed(ILogger logger, string error);

    [LoggerMessage(Level = LogLevel.Error, Message = "Handling a bot update failed.")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
