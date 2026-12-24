using BuildingHub.Domain.Common;
using BuildingHub.Domain.Ledger;
using BuildingHub.Domain.Rules;

namespace BuildingHub.Domain.Charges;

/// <summary>Who pays the charges of a category (R-0008 FR-2).</summary>
public enum PayerRole
{
    Resident,
    Owner,
}

/// <summary>What the manager enters for a cost category. The accounts are ids of the building's chart.</summary>
public sealed record CostCategoryInput(
    string? NameFa,
    string? NameEn,
    PayerRole Payer,
    FundCode Fund,
    long? IncomeAccountId,
    long? ExpenseAccountId,
    VacancyTreatment Vacancy,
    decimal? VacancyPercent);

/// <summary>
/// A kind of cost (<c>Charges.CostCategory</c>, R-0008 FR-2, FR-4; R-0012 FR-1): who pays it, from which fund, on which
/// accounts, and what a vacant apartment pays of it unless a charge line or a rule says otherwise. Without an income
/// account it is not charged; without an expense account nothing is spent on it.
/// </summary>
public sealed class CostCategory : TrackedEntity, ITenantOwned
{
    public const int NameMaxLength = 60;

    private CostCategory()
    {
        NameFa = "";
        NameEn = "";
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public string NameFa { get; private set; }

    public string NameEn { get; private set; }

    public PayerRole Payer { get; private set; }

    public FundCode Fund { get; private set; }

    public long? IncomeAccountId { get; private set; }

    /// <summary>Its type says whether an expense is operational, capital or exceptional.</summary>
    public long? ExpenseAccountId { get; private set; }

    public VacancyTreatment Vacancy { get; private set; }

    /// <summary>Set exactly for <see cref="VacancyTreatment.Percentage"/>.</summary>
    public decimal? VacancyPercent { get; private set; }

    /// <summary>False when new charges and expenses do not offer the category.</summary>
    public bool IsActive { get; private set; } = true;

    public static Result<CostCategory> Create(CostCategoryInput input)
    {
        var category = new CostCategory();
        var errors = category.Change(input);
        return errors.Count == 0 ? category : Result.Failure<CostCategory>(errors);
    }

    /// <summary>Changes the category; nothing changes when there are errors. The caller checks the accounts, and
    /// <see cref="ChangesPosting"/> for a category in use.</summary>
    public IReadOnlyList<DomainError> Change(CostCategoryInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var errors = new List<DomainError>();
        var fa = TextRules.RequiredText(input.NameFa, NameMaxLength, "nameFa", errors);
        var en = TextRules.RequiredText(input.NameEn, NameMaxLength, "nameEn", errors);
        Check(Enum.IsDefined(input.Payer), TextRules.InvalidFormat, "payer");
        Check(Enum.IsDefined(input.Fund), TextRules.InvalidFormat, "fund");
        Check(input.IncomeAccountId is not null || input.ExpenseAccountId is not null, TextRules.Required, "expenseAccountId");
        errors.AddRange(RuleSettings.CheckVacancy(input.Vacancy, input.VacancyPercent));
        if (errors.Count == 0)
        {
            (NameFa, NameEn, Payer, Fund) = (fa, en, input.Payer, input.Fund);
            (IncomeAccountId, ExpenseAccountId) = (input.IncomeAccountId, input.ExpenseAccountId);
            (Vacancy, VacancyPercent) = (input.Vacancy, input.VacancyPercent);
        }

        return errors;

        void Check(bool valid, string code, string field)
        {
            if (!valid)
            {
                errors.Add(new DomainError(code, field));
            }
        }
    }

    /// <summary>Whether <paramref name="input"/> has another payer, fund or account, which is fixed once a record uses
    /// the category.</summary>
    public bool ChangesPosting(CostCategoryInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return (input.Payer, input.Fund, input.IncomeAccountId, input.ExpenseAccountId) != (Payer, Fund, IncomeAccountId, ExpenseAccountId);
    }

    public void SetActive(bool isActive) => IsActive = isActive;
}
