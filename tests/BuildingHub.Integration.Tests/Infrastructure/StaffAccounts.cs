using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using BuildingHub.Application.Access;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Building;
using BuildingHub.Domain.Access;
using BuildingHub.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Role = BuildingHub.Domain.Access.Role;

namespace BuildingHub.Integration.Tests.Infrastructure;

/// <summary>Signed-in clients for each role. Extra accounts are created directly with the application's own services,
/// so tests of other features do not depend on the account administration endpoints.</summary>
public static class StaffAccounts
{
    public const string Password = "staff-pass-8842-z";

    private static int _phones;

    /// <summary>TOTP keys of the accounts this helper enrolled, per app host.</summary>
    private static readonly ConditionalWeakTable<AppHost, ConcurrentDictionary<string, string>> Keys = new();

    /// <summary>Creates an account with <paramref name="role"/> assigned (or no role when null) and returns its id. A
    /// building role is assigned in the building of <see cref="Access.SetupData"/>.</summary>
    public static async Task<long> CreateAsync(AppHost host, string userName, Role? role)
    {
        ArgumentNullException.ThrowIfNull(host);
        await using var scope = host.Factory.Services.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<IUserAccounts>();
        var id = (await accounts.CreateAsync(new NewAccount(userName, "Sample " + userName, NextPhone(), null, Password), CancellationToken.None)).Value;
        if (role is not null)
        {
            if (role != Role.Administrator)
            {
                await AppHost.EnterSampleBuildingAsync(scope.ServiceProvider);
            }

            var db = scope.ServiceProvider.GetRequiredService<BuildingHubDbContext>();
            db.RoleAssignments.Add(RoleAssignment.Create(id, role.Value, new DateOnly(2000, 1, 1)).Value);
            await db.SaveChangesAsync();
        }

        return id;
    }

    /// <summary>A unique synthetic phone number in international form.</summary>
    public static string NextPhone() =>
        "+98913" + Interlocked.Increment(ref _phones).ToString("D7", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>A client signed in as <paramref name="login"/>, with TOTP enrolled when the roles require it.</summary>
    public static async Task<ApiClient> SignInAsync(AppHost host, string login, string password, bool followRedirects = true)
    {
        ArgumentNullException.ThrowIfNull(host);
        var keys = Keys.GetOrCreateValue(host);
        var client = host.CreateClient(followRedirects);
        switch (await client.LoginAsync(login, password))
        {
            case LoginOutcome.TotpEnrolmentRequired:
                var setup = await client.PostOkAsync<TotpSetupResponse>("access/account/totp/setup", null);
                await client.PostOkAsync<TotpEnableResponse>("access/account/totp/enable", new TotpEnableRequest(Totp.Code(setup.SharedKey, DateTimeOffset.UtcNow)));
                keys[login] = setup.SharedKey;
                break;
            case LoginOutcome.TotpRequired:
                await client.PostOkAsync<LoginResponse>("access/session/totp", new TotpLoginRequest(Totp.Code(keys[login], DateTimeOffset.UtcNow), null));
                break;
        }

        await client.GetSessionAsync();
        return client;
    }
}
