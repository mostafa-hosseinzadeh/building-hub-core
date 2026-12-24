using BuildingHub.Application.Common;
using BuildingHub.Contracts.Treasury;
using BuildingHub.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Application.Treasury;

/// <summary>Names money accounts in answers, with the account number masked for everyone.</summary>
internal static class MoneyAccountReferences
{
    public static async Task<IReadOnlyDictionary<long, MoneyAccountReference>> ByIdAsync(IAppDb db, IEnumerable<long?> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.OfType<long>().Distinct().ToList();
        return wanted.Count == 0
            ? new Dictionary<long, MoneyAccountReference>()
            : await db.MoneyAccounts.AsNoTracking().Where(a => wanted.Contains(a.Id))
                .Select(a => new
                {
                    a.Id,
                    a.Kind,
                    Bank = db.Banks.Where(b => b.Id == a.BankId).Select(b => new { b.NameFa, b.NameEn }).FirstOrDefault(),
                    Number = db.MoneyAccountNumbers.Where(n => n.MoneyAccountId == a.Id && n.Kind == BankNumberKind.Account).Select(n => n.Value).FirstOrDefault(),
                })
                .ToDictionaryAsync(
                    a => a.Id,
                    a => new MoneyAccountReference(a.Id, (Contracts.Treasury.MoneyAccountKind)(int)a.Kind, a.Bank?.NameFa, a.Bank?.NameEn, a.Number is null ? null : BankNumbers.Last4(a.Number)),
                    cancellationToken);
    }
}
