using System.Text.Json.Serialization;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Contracts.Rules;

namespace BuildingHub.Contracts.Charges;

/// <summary>Who pays the charges of a cost category (R-0008 FR-2).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PayerRole>))]
public enum PayerRole
{
    Resident,
    Owner,
}

/// <summary>An account of the chart named by a record.</summary>
public sealed record AccountReference(long Id, string Code, string NameFa, string NameEn, AccountType Type);

/// <summary>A cost category of the building (R-0008 FR-2, FR-4). Without <c>IncomeAccount</c> it is not offered in charges,
/// without <c>ExpenseAccount</c> not in expenses; the type of the expense account says whether its expenses are operational
/// or capital. While <c>IsInUse</c>, its payer, fund and accounts stay as they are.</summary>
public sealed record CostCategoryItem(
    long Id,
    string NameFa,
    string NameEn,
    PayerRole Payer,
    FundCode Fund,
    AccountReference? IncomeAccount,
    AccountReference? ExpenseAccount,
    VacancyTreatment Vacancy,
    decimal? VacancyPercent,
    bool IsActive,
    bool IsInUse);

/// <summary>Adds or changes a cost category. <c>VacancyPercent</c> is given exactly for
/// <see cref="VacancyTreatment.Percentage"/>.</summary>
public sealed record SaveCostCategoryRequest(
    string? NameFa,
    string? NameEn,
    PayerRole Payer,
    FundCode Fund,
    long? IncomeAccountId,
    long? ExpenseAccountId,
    VacancyTreatment Vacancy,
    decimal? VacancyPercent = null);
