using BuildingHub.Contracts.Charges;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Contracts.Rules;
using BuildingHub.Web.Client.Formatting;

namespace BuildingHub.Web.Client.Features.Treasury;

/// <summary>A cost category as typed (R-0008 FR-2, FR-4). It needs an income account, an expense account, or both.</summary>
public sealed class CostCategoryDraft
{
    public string? NameFa { get; set; }

    public string? NameEn { get; set; }

    public PayerRole Payer { get; set; } = PayerRole.Resident;

    public FundCode Fund { get; set; } = FundCode.ResidentOperating;

    public long? IncomeAccountId { get; set; }

    public long? ExpenseAccountId { get; set; }

    public VacancyTreatment Vacancy { get; set; } = VacancyTreatment.Full;

    public string? VacancyPercent { get; set; }

    public bool HasAccount => IncomeAccountId is not null || ExpenseAccountId is not null;

    /// <summary>Null while the text is not a percentage above 0 and below 100.</summary>
    public decimal? Percent => NumberText.TryParseDecimal(VacancyPercent, out var percent) && percent is > 0 and < 100 ? percent : null;

    public bool IsComplete => !string.IsNullOrWhiteSpace(NameFa) && !string.IsNullOrWhiteSpace(NameEn) && HasAccount && (Vacancy != VacancyTreatment.Percentage || Percent is not null);

    public static CostCategoryDraft From(CostCategoryItem category)
    {
        ArgumentNullException.ThrowIfNull(category);
        return new()
        {
            NameFa = category.NameFa,
            NameEn = category.NameEn,
            Payer = category.Payer,
            Fund = category.Fund,
            IncomeAccountId = category.IncomeAccount?.Id,
            ExpenseAccountId = category.ExpenseAccount?.Id,
            Vacancy = category.Vacancy,
            VacancyPercent = category.VacancyPercent is { } percent ? NumberText.Format(percent) : null,
        };
    }

    public SaveCostCategoryRequest ToRequest() =>
        new(NameFa?.Trim(), NameEn?.Trim(), Payer, Fund, IncomeAccountId, ExpenseAccountId, Vacancy, Vacancy == VacancyTreatment.Percentage ? Percent : null);
}
