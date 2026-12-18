using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Tenancy;
using BuildingHub.Domain.Common;
using Microsoft.EntityFrameworkCore;
using DomainMessenger = BuildingHub.Domain.Platform.Messenger;

namespace BuildingHub.Application.Tenancy;

/// <summary>The installation's settings, by the administrator (R-0023 FR-6, FR-11): the managers' daily lookup limit
/// the platform bot's messenger and user name, and how many buildings one user may create (step T.3c). Changes are audited in the platform chain.</summary>
public sealed class PlatformSettingsService(IAppDb db, AuditLog audit)
{
    public async Task<PlatformSettingsResponse> GetAsync(CancellationToken cancellationToken) =>
        Describe(await db.PlatformSettings.AsNoTracking().SingleAsync(cancellationToken));

    public Task<Result<PlatformSettingsResponse>> UpdateAsync(UpdatePlatformSettingsRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return db.InTransactionAsync<PlatformSettingsResponse>(
            async token =>
            {
                var settings = await db.PlatformSettings.SingleAsync(token);
                var updated = settings.Update(input.LookupLimitPerDay, (DomainMessenger)(int)input.BotMessenger, input.BotUserName, input.MaxBuildingsPerUser);
                if (!updated.IsSuccess)
                {
                    return Result.Failure<PlatformSettingsResponse>(updated.Errors);
                }

                audit.Record("platform.settings_changed", "PlatformSettings", settings.Id, new
                {
                    settings.LookupLimitPerDay,
                    BotMessenger = settings.BotMessenger.ToString(),
                    settings.BotUserName,
                    settings.MaxBuildingsPerUser,
                });
                await db.SaveAsync(token);
                return Describe(settings);
            },
            cancellationToken);
    }

    private static PlatformSettingsResponse Describe(Domain.Platform.PlatformSettings settings) => new(
        settings.LookupLimitPerDay,
        (Messenger)(int)settings.BotMessenger,
        settings.BotUserName,
        settings.BotLink,
        settings.MaxBuildingsPerUser);
}
