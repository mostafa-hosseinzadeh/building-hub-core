using System.Threading.Channels;
using BuildingHub.Application.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace BuildingHub.Infrastructure.Email;

/// <summary>Email waiting to be sent. Requests only queue a message, so a "forgot password" answer takes as long for an
/// unknown login as for a real one and never waits for the SMTP server. Messages are kept in memory: one lost on a
/// restart is asked for again by the person.</summary>
public sealed class EmailOutbox
{
    private readonly Channel<EmailMessage> _messages = Channel.CreateBounded<EmailMessage>(
        new BoundedChannelOptions(100) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });

    /// <summary>False when the queue is full; the message is dropped.</summary>
    public bool TryEnqueue(EmailMessage message) => _messages.Writer.TryWrite(message);

    internal ChannelReader<EmailMessage> Reader => _messages.Reader;
}

/// <summary>Sends queued email one message at a time. Failures are logged without the recipient or content.</summary>
internal sealed partial class EmailOutboxWorker(EmailOutbox queue, IServiceScopeFactory scopes, ILogger<EmailOutboxWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var message in queue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<IEmailSender>().SendAsync(message, stoppingToken);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                LogSendFailed(logger, e);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "An email could not be sent.")]
    private static partial void LogSendFailed(ILogger logger, Exception exception);
}
