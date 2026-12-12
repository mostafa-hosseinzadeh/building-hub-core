namespace BuildingHub.Contracts.Building;

public sealed record BuildingResponse(
    string Name,
    string? Address,
    string TimeZone,
    int FiscalYearStartMonth,
    int FiscalYearStartDay,
    DateOnly GoLiveDate,
    CurrencyUnit DefaultCurrencyUnit,
    DigitStyle DefaultDigits,
    bool IsLive);
