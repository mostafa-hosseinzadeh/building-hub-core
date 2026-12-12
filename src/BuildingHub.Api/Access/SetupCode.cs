using System.Security.Cryptography;
using System.Text;
using BuildingHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Api.Access;

/// <summary>
/// The one-time code the setup wizard asks for, so that nobody who merely reaches a fresh installation can claim it.
/// Taken from <c>Setup:Code</c> when configured; otherwise random per start and written to the log while the
/// building is not set up.
/// </summary>
internal sealed class SetupCode(IConfiguration configuration)
{
    private readonly string _value = configuration["Setup:Code"] is { Length: > 0 } configured
        ? configured
        : RandomNumberGenerator.GetString("ABCDEFGHJKLMNPQRSTUVWXYZ23456789", 12);

    public string Value => _value;

    public bool Matches(string? candidate) =>
        candidate is not null
        && CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(candidate.Trim().ToUpperInvariant()),
            Encoding.UTF8.GetBytes(_value.ToUpperInvariant()));
}

/// <summary>Writes the setup code to the log while the building is not set up. Runs in the background, so a database
/// that is down at start-up does not delay the app.</summary>
internal sealed partial class SetupCodeAnnouncer(IServiceScopeFactory scopes, SetupCode code, ILogger<SetupCodeAnnouncer> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var cancellationToken = stoppingToken;
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<BuildingHubDbContext>();
            if (await db.Buildings.AnyAsync(cancellationToken))
            {
                return;
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            LogCheckFailed(logger, e);
        }

        LogSetupCode(logger, code.Value);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Setup is not complete. Setup code for the setup wizard: {SetupCode}")]
    private static partial void LogSetupCode(ILogger logger, string setupCode);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not check whether setup is complete")]
    private static partial void LogCheckFailed(ILogger logger, Exception exception);
}
