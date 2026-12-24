using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Charges;
using BuildingHub.Contracts.People;
using BuildingHub.Contracts.Rules;
using BuildingHub.Integration.Tests.Infrastructure;
using static BuildingHub.Integration.Tests.Ledger.LedgerData;
using static BuildingHub.Integration.Tests.People.PeopleData;
using static BuildingHub.Integration.Tests.Treasury.TreasuryData;

namespace BuildingHub.Integration.Tests.Charges;

/// <summary>Short forms the charge tests share. The period is Azar 1405, which ends today. Synthetic data only.</summary>
internal static class ChargeData
{
    public const string BuildingRoot = "buildings/sample-tower";
    public const string Batches = BuildingRoot + "/charges/batches";
    public const string Recurring = BuildingRoot + "/charges/recurring";

    public static readonly DateOnly FirstOfAzar = new(2026, 11, 22);

    public static RuleSettings Split(
        SplitMethod method, VacancyTreatment vacancy = VacancyTreatment.Full, decimal? percent = null, long unit = 0, decimal buffer = 0) =>
        new(method, vacancy, percent, Proration.DayBased, unit, buffer);

    /// <summary>An apartment with an owner and, when it is <paramref name="lived"/> in, a resident nobody named.</summary>
    public static async Task<Home> HomeAsync(ApiClient manager, string number, decimal area = 80, bool lived = true, int residents = 1, long? block = null)
    {
        var apartment = (await manager.PostOkAsync<ApartmentDetails>(
            BuildingRoot + "/apartments", new CreateApartmentRequest(number, 1, null, area, 1, 0, 1m, First1403, block))).Apartment.Id;
        var owner = await PersonAsync(manager, $"Owner {number}");
        var ownership = await TenureAsync(manager, Ownership(apartment, First1403, new CoOwnerShare(owner, 100)));
        var residency = lived ? await TenureAsync(manager, Residency(apartment, First1403)) : 0;
        if (lived)
        {
            await manager.PostOkAsync<HeadcountItem>(PeopleRoot + "/headcounts", new CreateHeadcountRequest(apartment, First1403, null, residents));
        }

        return new Home(apartment, ownership, residency);
    }

    public static async Task<long> TenureAsync(ApiClient manager, CreateTenureRequest tenure) =>
        (await manager.PostOkAsync<CreateTenureResponse>(PeopleRoot + "/tenures", tenure)).Tenures[0].Id;

    public static SaveChargeRequest Azar(params SaveChargeLine[] lines) => new("Azar", FirstOfAzar, Today, lines);

    public static Task<ChargeDetails> DraftAsync(ApiClient manager, params SaveChargeLine[] lines) => manager.PostOkAsync<ChargeDetails>(Batches, Azar(lines));

    public static Task<ChargePreview> PreviewAsync(ApiClient client, long charge) => client.GetOkAsync<ChargePreview>($"{Batches}/{charge}/preview");

    /// <summary>Previews a draft and issues what it showed.</summary>
    public static async Task<ChargeDetails> IssueAsync(ApiClient manager, long charge)
    {
        var preview = await PreviewAsync(manager, charge);
        Assert.Empty(preview.Problems);
        return await manager.PostOkAsync<ChargeDetails>($"{Batches}/{charge}/issue", new IssueChargeRequest(preview.Fingerprint, Today), Guid.NewGuid());
    }

    public static async Task<ChargeDetails> IssueAsync(ApiClient manager, params SaveChargeLine[] lines) => await IssueAsync(manager, (await DraftAsync(manager, lines)).Charge.Id);

    /// <summary>What each tenure owes of a line.</summary>
    public static IEnumerable<(long Tenure, long Rials)> Owed(this ChargeLineShares line) => line.Shares.Select(s => (s.TenureId, s.Share));

    /// <summary>An apartment with its ownership and residency; the residency is 0 where nobody lives.</summary>
    internal sealed record Home(long Id, long Owner, long Resident);
}
