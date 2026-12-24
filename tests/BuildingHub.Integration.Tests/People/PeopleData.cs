using BuildingHub.Application.Access;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.People;
using BuildingHub.Domain.Identity;
using BuildingHub.Integration.Tests.Access;
using BuildingHub.Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingHub.Integration.Tests.People;

/// <summary>Synthetic people and apartments for the people tests; no real names or numbers.</summary>
internal static class PeopleData
{
    // 1403/01/01, 1403/12/29 and 1404/01/01 in the official calendar (1403 is a leap year, so 1403/12/30 lies between).
    public static readonly DateOnly Farvardin1403 = new(2024, 3, 20);
    public static readonly DateOnly LastOf1403 = new(2025, 3, 19);
    public static readonly DateOnly Farvardin1404 = new(2025, 3, 21);

    /// <summary>Creates an apartment as the building's manager and returns its id.</summary>
    public static async Task<long> ApartmentAsync(AppHost host, string number)
    {
        using var manager = await StaffAccounts.SignInAsync(host, "manager", SetupData.ManagerPassword);
        var created = await manager.PostOkAsync<ApartmentDetails>("buildings/sample-tower/apartments", new CreateApartmentRequest(number, 1, null, 80, 1, 1, 1m, Farvardin1403));
        return created.Apartment.Id;
    }

    public const string Parties = "buildings/sample-tower/people/parties";

    /// <summary>A person's record: the first word of <paramref name="name"/> is the first name, the rest the last.</summary>
    public static SavePartyRequest Real(string name, string? mobile = null, string? email = null, string? nationalCode = null)
    {
        var space = name.IndexOf(' ', StringComparison.Ordinal);
        return space < 0
            ? new(PartyKind.Real, name, null, null, mobile, nationalCode, email)
            : new(PartyKind.Real, name[..space], name[(space + 1)..], null, mobile, nationalCode, email);
    }

    public static async Task<long> PersonAsync(ApiClient manager, string name, string? phone = null) =>
        (await manager.PostOkAsync<SavePartyResponse>(Parties, Real(name, phone))).Party.Id;

    /// <summary>Makes the account's holder a verified person with the account's phone, links the record to them and
    /// makes the account an active member, as accepting an invitation does (ADR 0021; InvitationTests cover the flow).</summary>
    public static Task LinkAsync(AppHost host, long partyId, long userId) => host.WithDbAsync(async db =>
    {
        var party = await db.Parties.SingleAsync(p => p.Id == partyId);
        var user = await db.Users.SingleAsync(u => u.Id == userId);
        var person = await db.VerifiedPersons.SingleOrDefaultAsync(v => v.UserAccountId == userId);
        if (person is null)
        {
            person = VerifiedPerson.Create(user.PhoneNumber, party.FirstName ?? "Sample", party.LastName ?? "Person", DateTimeOffset.UtcNow).Value;
            person.AttachAccount(userId);
            db.VerifiedPersons.Add(person);
            await db.SaveChangesAsync();
        }

        party.Link(person.Id, person.FirstName, person.LastName, person.Mobile);
        await db.SaveChangesAsync();
        await StaffAccounts.ActivateAsync(db, userId);
        return 0;
    });

    /// <summary>Creates a verified person who has no account, for lookups.</summary>
    public static Task<long> VerifiedPersonAsync(AppHost host, string mobile, string firstName, string lastName) => host.WithDbAsync(async db =>
    {
        var person = VerifiedPerson.Create(mobile, firstName, lastName, DateTimeOffset.UtcNow).Value;
        db.VerifiedPersons.Add(person);
        await db.SaveChangesAsync();
        return person.Id;
    });

    /// <summary>Creates an account with a password for the holder of <paramref name="phone"/> and links the record to
    /// it; returns the account's id.</summary>
    public static async Task<long> AccountForAsync(AppHost host, long partyId, string phone, string password)
    {
        await using var scope = host.Factory.Services.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<IUserAccounts>();
        var id = (await accounts.CreateAsync(new NewAccount(null, "Sample Holder", phone, null, password), CancellationToken.None)).Value;
        await LinkAsync(host, partyId, id);
        return id;
    }

    public static CreateTenureRequest Residency(long apartmentId, DateOnly from, DateOnly? to = null, long? contactId = null) =>
        new(apartmentId, TenureKind.Residency, from, to, contactId, null);

    public static CreateTenureRequest Ownership(long apartmentId, DateOnly from, params CoOwnerShare[] coOwners) =>
        new(apartmentId, TenureKind.Ownership, from, null, null, coOwners);
}
