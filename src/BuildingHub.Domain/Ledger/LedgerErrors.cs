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

    /// <summary>Another account of the building has the code.</summary>
    public const string AccountCodeTaken = "ledger.account_code_taken";

    /// <summary>The system posts to the account itself, so it stays active (R-0007 FR-1).</summary>
    public const string AccountIsSystem = "ledger.account_is_system";

    /// <summary>The account has a balance in an open fiscal year, so it stays active (R-0007 FR-1).</summary>
    public const string AccountHasBalance = "ledger.account_has_balance";

    /// <summary>A manual adjusting entry must not use the account (R-0007 FR-9).</summary>
    public const string AccountNotAllowed = "ledger.account_not_allowed";

    /// <summary>Only adjusting entries are reversed from the journal (R-0007 FR-3).</summary>
    public const string EntryNotReversible = "ledger.entry_not_reversible";

    /// <summary>The entry was reversed already; an entry is reversed once.</summary>
    public const string AlreadyReversed = "ledger.already_reversed";

    /// <summary>A fiscal year closes only after it has ended (R-0007 FR-7).</summary>
    public const string YearNotEnded = "ledger.year_not_ended";

    /// <summary>Years close in order, and only the last closed year reopens (R-0007 FR-7).</summary>
    public const string YearOrder = "ledger.year_order";

    /// <summary>The fiscal year to reopen is open.</summary>
    public const string YearNotClosed = "ledger.year_not_closed";

    /// <summary>Fiscal years start on that day already.</summary>
    public const string StartUnchanged = "ledger.start_unchanged";

    /// <summary>No change of the fiscal-year start is waiting, or its gap-filler period started (R-0007 FR-5).</summary>
    public const string NoPlannedChange = "ledger.no_planned_change";
}
