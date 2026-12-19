using System.Text.Json.Serialization;

namespace BuildingHub.Contracts.Building;

[JsonConverter(typeof(JsonStringEnumConverter<CurrencyUnit>))]
public enum CurrencyUnit
{
    /// <summary>Rials, the stored unit.</summary>
    Irr,

    /// <summary>Tomans (10 rials), display only.</summary>
    Irt,
}

[JsonConverter(typeof(JsonStringEnumConverter<DigitStyle>))]
public enum DigitStyle
{
    Western,
    Persian,
}

/// <summary>The installation wizard (R-0023 FR-1): creates the first administrator. Open while
/// <c>Setup:WizardEnabled</c> is not false and no administrator exists; it needs no setup code. <c>MonthBasis</c> is
/// the month basis of subscription periods, chosen once here (R-0026; owner's decision at the start of step T.5);
/// Jalali when null.</summary>
public sealed record SetupRequest(NewAccount Administrator, Billing.MonthBasis? MonthBasis = null);

/// <summary>A new building (R-0023 FR-2). <c>Route</c> is the building's address in the site and the API (R-0023
/// FR-3), or null to set it later. <c>TimeZone</c> is an IANA name; <c>Asia/Tehran</c> when empty.</summary>
public sealed record BuildingSetup(
    string? Route,
    string Name,
    string? Address,
    string? TimeZone,
    DateOnly GoLiveDate,
    CurrencyUnit DefaultCurrencyUnit,
    DigitStyle DefaultDigits);

/// <summary>An account with a password. The phone number is the main identity and a login name (R-0003 FR-8);
/// the user name is an optional second login name.</summary>
public sealed record NewAccount(string? UserName, string DisplayName, string Phone, string? Email, string Password);

public sealed record SetupResponse(long AdministratorUserId);
