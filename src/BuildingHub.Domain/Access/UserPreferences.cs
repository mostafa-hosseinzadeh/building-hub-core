namespace BuildingHub.Domain.Access;

/// <summary>The interface language (R-0003 FR-6, R-0018). Persian is the default.</summary>
public enum UiLanguage
{
    Fa,
    En,
}

/// <summary>How dates are shown (R-0018). Jalali, by the official table, is the default; storage is always Gregorian.</summary>
public enum CalendarSystem
{
    Jalali,
    Gregorian,
}
