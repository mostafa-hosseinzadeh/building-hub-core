using BuildingHub.Domain.Common;
using BuildingHub.Domain.Ledger;
using BuildingHub.Domain.Rules;

namespace BuildingHub.Domain.Charges;

/// <summary>The cost categories every building starts with, read from the embedded <c>CostCategories.csv</c>, which holds
/// the list the owner accepted with the prototypes of M3.</summary>
public static class StartingCategories
{
    /// <summary>New categories for a new building whose accounts have these ids by code.</summary>
    public static IReadOnlyList<CostCategory> Create(IReadOnlyDictionary<string, long> accountIds)
    {
        ArgumentNullException.ThrowIfNull(accountIds);
        return [.. SeedFile.Rows("Charges.CostCategories.csv", "NameFa,NameEn,Payer,Fund,IncomeAccount,ExpenseAccount,Vacancy")
            .Select(r => CostCategory.Create(new CostCategoryInput(
                r[0], r[1], Enum.Parse<PayerRole>(r[2]), Enum.Parse<FundCode>(r[3]), Account(r[4]), Account(r[5]), Enum.Parse<VacancyTreatment>(r[6]), null)).Value)];

        long? Account(string code) => code.Length == 0 ? null : accountIds[code];
    }
}
