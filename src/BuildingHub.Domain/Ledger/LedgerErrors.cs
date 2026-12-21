namespace BuildingHub.Domain.Ledger;

public static class LedgerErrors
{
    /// <summary>The debits and credits of each fund in an entry must be equal (R-0007 FR-3, AC-1).</summary>
    public const string FundUnbalanced = "ledger.fund_unbalanced";

    /// <summary>The fiscal year of the entry's date is closed (R-0007 FR-7, AC-4).</summary>
    public const string PeriodClosed = "ledger.period_closed";

    /// <summary>No fiscal year covers the date: it is before the year of the go-live date, or after the next year.</summary>
    public const string NoFiscalYear = "ledger.no_fiscal_year";

    /// <summary>The account was deactivated and takes no new entries (R-0007 FR-1).</summary>
    public const string AccountInactive = "ledger.account_inactive";
}
