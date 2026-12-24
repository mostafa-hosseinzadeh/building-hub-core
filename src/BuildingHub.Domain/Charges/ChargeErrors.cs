namespace BuildingHub.Domain.Charges;

public static class ChargeErrors
{
    /// <summary>A record uses the cost category, so its payer, fund and accounts no longer change (R-0008 FR-2).</summary>
    public const string CategoryInUse = "charges.category_in_use";

    /// <summary>Another cost category of the building has the name.</summary>
    public const string CategoryNameTaken = "charges.category_name_taken";

    /// <summary>The cost category was deactivated, or has no account for this use.</summary>
    public const string CategoryNotOffered = "charges.category_not_offered";
}
