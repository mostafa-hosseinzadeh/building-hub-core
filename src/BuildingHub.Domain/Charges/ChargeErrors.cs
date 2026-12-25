namespace BuildingHub.Domain.Charges;

public static class ChargeErrors
{
    /// <summary>A record uses the cost category, so its payer, fund and accounts no longer change (R-0008 FR-2).</summary>
    public const string CategoryInUse = "charges.category_in_use";

    /// <summary>Another cost category of the building has the name.</summary>
    public const string CategoryNameTaken = "charges.category_name_taken";

    /// <summary>The cost category was deactivated, or has no account for this use.</summary>
    public const string CategoryNotOffered = "charges.category_not_offered";

    /// <summary>On some days of the period neither a resident nor an owner owes an apartment's share (R-0008 FR-13).</summary>
    public const string NoPayer = "charges.no_payer";

    /// <summary>The area, ratio or number of residents a line is split by is not recorded for some days of an apartment
    /// that has a share.</summary>
    public const string ValueMissing = "charges.value_missing";

    /// <summary>Every apartment of the line is exempt or has no share, so nobody would pay it.</summary>
    public const string NobodyPays = "charges.nobody_pays";

    /// <summary>No version of the rule a line follows is in force on the last day of the period.</summary>
    public const string RuleNotInForce = "charges.rule_not_in_force";

    /// <summary>The rule of a line splits by a total or an amount per apartment, and the line has the other.</summary>
    public const string AmountMissing = "charges.amount_missing";

    /// <summary>The expense a line recovers was reversed.</summary>
    public const string ExpenseReversed = "charges.expense_reversed";

    /// <summary>The charge was issued, so it no longer changes (R-0008 FR-9).</summary>
    public const string BatchIssued = "charges.batch_issued";

    /// <summary>Only an issued charge is reversed.</summary>
    public const string BatchNotIssued = "charges.batch_not_issued";

    /// <summary>Payments were allocated to debts of the charge (R-0008 AC-6).</summary>
    public const string BatchHasPayments = "charges.batch_has_payments";

    /// <summary>The shares are not the ones the manager saw in the preview.</summary>
    public const string PreviewOutdated = "charges.preview_outdated";

    /// <summary>The recurring charge was issued for days of the period already (R-0008 FR-10).</summary>
    public const string PeriodAlreadyIssued = "charges.period_already_issued";

    /// <summary>The recurring charge is stopped.</summary>
    public const string RecurringStopped = "charges.recurring_stopped";
}
