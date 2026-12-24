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
}
