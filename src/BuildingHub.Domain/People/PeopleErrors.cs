namespace BuildingHub.Domain.People;

public static class PeopleErrors
{
    /// <summary>The shares of an ownership tenure's co-owners must total 100% (R-0002 AC-1).</summary>
    public const string CoOwnerSharesNot100 = "people.coowner_shares_not_100";

    /// <summary>Tenures of one kind never overlap for an apartment (R-0002 FR-8, AC-2).</summary>
    public const string TenureOverlap = "people.tenure_overlap";

    /// <summary>Headcount periods never overlap for an apartment (R-0002 FR-8).</summary>
    public const string HeadcountOverlap = "people.headcount_overlap";

    /// <summary>Explicit vacancy periods never overlap for an apartment.</summary>
    public const string VacancyOverlap = "people.vacancy_overlap";

    /// <summary>The payment detail is the default one while others exist: make another the default first (R-0027
    /// FR-4).</summary>
    public const string PaymentDetailIsDefault = "people.payment_detail_is_default";

    /// <summary>Another service category has the name (R-0027 FR-1).</summary>
    public const string CategoryNameTaken = "people.category_name_taken";

    public const string EndBeforeStart = "validation.end_before_start";
    public const string Duplicate = "validation.duplicate";
    public const string NotApplicable = "validation.not_applicable";
    public const string UnknownReference = "validation.unknown_reference";
    public const string OutOfRange = "validation.out_of_range";
    public const string Required = "validation.required";
}
