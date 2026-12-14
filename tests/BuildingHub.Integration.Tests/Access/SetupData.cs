using BuildingHub.Contracts.Building;
using BuildingHub.Integration.Tests.Infrastructure;

namespace BuildingHub.Integration.Tests.Access;

/// <summary>Synthetic setup data; no real people.</summary>
internal static class SetupData
{
    public const string AdminPassword = "admin-pass-7319-x";
    public const string ManagerPassword = "manager-pass-5521-y";

    /// <summary>The route of the building setup creates.</summary>
    public const string Route = "sample-tower";

    public static SetupRequest Request(bool administratorIsManager = false) => new(
        AppHost.SetupCode,
        new BuildingSetup(Route, "Sample Tower", "1 Sample Street", null, new DateOnly(2026, 3, 21), CurrencyUnit.Irt, DigitStyle.Western),
        new NewAccount("admin", "Sample Admin", "0912 000 0001", null, AdminPassword),
        administratorIsManager,
        administratorIsManager ? null : new NewAccount("manager", "Sample Manager", "+98 912 000 0002", "manager@example.org", ManagerPassword));

    public static async Task<SetupResponse> RunAsync(AppHost host, bool administratorIsManager = false)
    {
        ArgumentNullException.ThrowIfNull(host);
        using var client = host.CreateClient();
        return await client.PostOkAsync<SetupResponse>("building/setup", Request(administratorIsManager));
    }
}
