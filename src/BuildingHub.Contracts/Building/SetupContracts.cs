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

/// <summary>The setup wizard (R-0001 FR-4): one request creates the building, the first administrator and the first
/// management term. <c>SetupCode</c> is the one-time code the server writes to its log until setup is done.
/// <c>AdministratorIsManager</c> is true when the administrator is also the first manager; otherwise <c>Manager</c>
/// describes a second account.</summary>
public sealed record SetupRequest(
    string SetupCode,
    BuildingSetup Building,
    NewAccount Administrator,
    bool AdministratorIsManager,
    NewAccount? Manager);

/// <summary>The building part of the setup wizard. <c>TimeZone</c> is an IANA name; <c>Asia/Tehran</c> when empty.</summary>
public sealed record BuildingSetup(
    string Name,
    string? Address,
    string? TimeZone,
    DateOnly GoLiveDate,
    CurrencyUnit DefaultCurrencyUnit,
    DigitStyle DefaultDigits);

/// <summary>An account with a password. The phone number is the main identity and a login name (R-0003 FR-8);
/// the user name is an optional second login name.</summary>
public sealed record NewAccount(string? UserName, string DisplayName, string Phone, string? Email, string Password);

public sealed record SetupResponse(long BuildingId, long AdministratorUserId, long ManagerUserId);
