using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using BuildingHub.Application.Access;
using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Building;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Identity;
using BuildingHub.Domain.People;
using BuildingHub.Domain.Tenancy;
using BuildingHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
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

    /// <summary>Creates an account with <paramref name="role"/> assigned (or no role when null) and returns its id. The
    /// building role auditor is held in the building of <see cref="Access.SetupData"/> the way an accepted invitation
    /// gives it (ADR 0021): a record of the building holds the assignment and is linked to the account's verified
    /// person, whose membership is active.</summary>
    public static async Task<long> CreateAsync(AppHost host, string userName, Role? role)
    {
        ArgumentNullException.ThrowIfNull(host);
        await using var scope = host.Factory.Services.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<IUserAccounts>();
        var phone = NextPhone();
        var id = (await accounts.CreateAsync(new NewAccount(userName, "Sample " + userName, phone, null, Password), CancellationToken.None)).Value;
        var db = scope.ServiceProvider.GetRequiredService<BuildingHubDbContext>();
        if (role == Role.Administrator)
        {
            db.RoleAssignments.Add(RoleAssignment.Create(id, role.Value, new DateOnly(2000, 1, 1)).Value);
            await db.SaveChangesAsync();
        }
        else if (role is not null)
        {
            await AppHost.EnterSampleBuildingAsync(scope.ServiceProvider);
            var party = await MemberAsync(db, id, phone, "Sample", userName, host.Clock.GetUtcNow());
            db.RoleAssignments.Add(RoleAssignment.ForParty(party.Id, role.Value, new DateOnly(2000, 1, 1)).Value);
            await db.SaveChangesAsync();
        }

        return id;
    }

    /// <summary>In the building <paramref name="db"/> works in: a record linked to a verified person who owns the
    /// account, and the account's active membership, as an accepted invitation leaves them.</summary>
    public static async Task<BuildingParty> MemberAsync(BuildingHubDbContext db, long userId, string phone, string firstName, string lastName, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(db);
        var person = await db.VerifiedPersons.SingleOrDefaultAsync(v => v.UserAccountId == userId);
        if (person is null)
        {
            person = VerifiedPerson.Create(phone, firstName, lastName, now).Value;
            person.AttachAccount(userId);
            db.VerifiedPersons.Add(person);
        }

        var party = BuildingParty.Create(new PartyInput(PartyKind.Real, firstName, lastName, null, phone, null, null)).Value;
        db.Parties.Add(party);
        await db.SaveChangesAsync();
        party.Link(person.Id, person.FirstName, person.LastName, person.Mobile);
        await ActivateAsync(db, userId);
        return party;
    }

    /// <summary>Makes the account an active member of the building <paramref name="db"/> works in.</summary>
    public static async Task ActivateAsync(BuildingHubDbContext db, long userId)
    {
        ArgumentNullException.ThrowIfNull(db);
        var membership = await db.Memberships.SingleOrDefaultAsync(m => m.UserId == userId);
        if (membership is null)
        {
            db.Memberships.Add(Membership.Start(userId, MembershipStatus.Active));
        }
        else
        {
            membership.MoveTo(MembershipStatus.Active);
        }

        await db.SaveChangesAsync();
    }

    /// <summary>A unique synthetic phone number in international form.</summary>
    public static string NextPhone() =>
        "+98913" + Interlocked.Increment(ref _phones).ToString("D7", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>A current TOTP code of <paramref name="login"/>, enrolled by <see cref="SignInAsync"/>.</summary>
    public static string TotpCode(AppHost host, string login) => Totp.Code(Keys.GetOrCreateValue(host)[login], DateTimeOffset.UtcNow);

    /// <summary>Enrols TOTP for the client's account and returns a function giving its current code.</summary>
    public static async Task<Func<string>> EnrolTotpAsync(ApiClient client)
    {
        ArgumentNullException.ThrowIfNull(client);
        var setup = await client.PostOkAsync<TotpSetupResponse>("access/account/totp/setup", null);
        await client.PostOkAsync<TotpEnableResponse>("access/account/totp/enable", new TotpEnableRequest(Totp.Code(setup.SharedKey, DateTimeOffset.UtcNow)));
        await client.GetSessionAsync();
        return () => Totp.Code(setup.SharedKey, DateTimeOffset.UtcNow);
    }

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
