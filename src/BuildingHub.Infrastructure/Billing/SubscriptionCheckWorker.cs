using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace BuildingHub.Infrastructure.Billing;

/// <summary>Runs the subscription check (R-0026 FR-1b, FR-6) every <c>Billing:CheckIntervalMinutes</c> minutes, 60 by
/// default; each reminder is sent once however often it runs. 0 turns it off (tests run the check themselves). The job
/// runner of step 1.7 takes it over.</summary>
internal sealed partial class SubscriptionCheckWorker(IServiceScopeFactory scopes, IConfiguration configuration, ILogger<SubscriptionCheckWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var minutes = configuration.GetValue("Billing:CheckIntervalMinutes", 60);
        if (minutes <= 0)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<Application.Billing.SubscriptionReminders>().RunAsync(stoppingToken);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                LogFailed(logger, e);
            }

            await Task.Delay(TimeSpan.FromMinutes(minutes), stoppingToken);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The subscription check failed.")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
