using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.People;
using BuildingHub.Integration.Tests.Access;
using BuildingHub.Integration.Tests.Infrastructure;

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
        var created = await manager.PostOkAsync<ApartmentDetails>("buildings/sample-tower/apartments", new CreateApartmentRequest(number, 1, null, 80, 1, 1, Farvardin1403));
        return created.Apartment.Id;
    }

    public static async Task<long> PersonAsync(ApiClient manager, string name, string? phone = null) =>
        (await manager.PostOkAsync<PersonSummary>("buildings/sample-tower/people/persons", new SavePersonRequest(name, phone, null))).Id;

    public static CreateTenureRequest Residency(long apartmentId, DateOnly from, DateOnly? to = null, long? contactId = null) =>
        new(apartmentId, TenureKind.Residency, from, to, contactId, null);

    public static CreateTenureRequest Ownership(long apartmentId, DateOnly from, params CoOwnerShare[] coOwners) =>
        new(apartmentId, TenureKind.Ownership, from, null, null, coOwners);
}
