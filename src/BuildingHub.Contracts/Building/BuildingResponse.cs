namespace BuildingHub.Contracts.Building;

/// <summary>A building's settings. <c>Blocks</c> are its blocks in order; empty while it has one, so nothing mentions
/// blocks (R-0028 FR-2). <c>WarnMissingAttachments</c> says whether an expense without an attachment gives a warning
/// (R-0012 FR-5), <c>ChargeDueDays</c> how many days after its issue a charge is due (R-0008).</summary>
public sealed record BuildingResponse(
    string Name,
    string? Address,
    string TimeZone,
    int FiscalYearStartMonth,
    int FiscalYearStartDay,
    DateOnly GoLiveDate,
    CurrencyUnit DefaultCurrencyUnit,
    DigitStyle DefaultDigits,
    bool IsLive,
    IReadOnlyList<BlockReference>? Blocks = null,
    bool WarnMissingAttachments = true,
    int ChargeDueDays = 10);
