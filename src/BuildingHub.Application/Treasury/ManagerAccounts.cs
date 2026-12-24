using BuildingHub.Application.Access;
using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Application.People;
using BuildingHub.Contracts.Errors;
using BuildingHub.Contracts.Treasury;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Ledger;
using BuildingHub.Domain.People;
using BuildingHub.Domain.Treasury;
using Microsoft.EntityFrameworkCore;
using MoneyAccountKind = BuildingHub.Domain.Treasury.MoneyAccountKind;

namespace BuildingHub.Application.Treasury;

/// <summary>What the building owes its managers for what they paid themselves, by term, and paying it back (R-0012 FR-2,
/// R-0027 FR-6).</summary>
public sealed class ManagerAccounts(
    IAppDb db,
    TreasuryPosting treasury,
    PaymentDetails payments,
    IUserAccounts users,
    IRequestContext request,
    Idempotency idempotency,
    AuditLog audit)
{
    /// <summary>The accounts by term, the latest first. The active manager, the auditor and the administrator see every term,
    /// because an earlier manager may still be owed; a past manager sees only theirs.</summary>
    public async Task<IReadOnlyList<ManagerAccount>> ListAsync(CancellationToken cancellationToken)
    {
        var userId = request.UserId;
        var all = request.Roles.Contains(Role.Manager) || request.Roles.Contains(Role.Auditor) || request.Roles.Contains(Role.Administrator);
        var terms = await db.ManagementTerms.AsNoTracking().Where(t => all || t.UserId == userId)
            .OrderByDescending(t => t.StartedAt).ThenByDescending(t => t.Id).ToListAsync(cancellationToken);
        var ids = terms.Select(t => t.Id).ToList();
        var withDetails = await db.PaymentDetails.AsNoTracking().Where(d => d.ManagementTermId != null && ids.Contains(d.ManagementTermId.Value))
            .Select(d => d.ManagementTermId!.Value).Distinct().ToListAsync(cancellationToken);
        var names = await users.FindManyAsync([.. terms.Select(t => t.UserId).Distinct()], cancellationToken);
        var lines = (await db.JournalLines.AsNoTracking()
                .Where(l => l.ManagementTermId != null && ids.Contains(l.ManagementTermId.Value)
                    && db.Accounts.Any(a => a.Id == l.AccountId && a.Code == ChartOfAccounts.PayableToManager))
                .Join(db.Funds, l => l.FundId, f => f.Id, (l, f) => new { Line = l, Fund = f.Code })
                .Join(db.JournalEntries, l => l.Line.JournalEntryId, e => e.Id, (l, e) => new
                {
                    l.Line.ManagementTermId,
                    l.Line.Id,
                    l.Line.DebitRials,
                    l.Line.CreditRials,
                    l.Fund,
                    EntryId = e.Id,
                    e.EntryDate,
                    e.Kind,
                    e.Description,
                    Reimbursement = e.SourceType == nameof(ManagerReimbursement) ? e.SourceId : null,
                    IsReversed = db.JournalEntries.Any(r => r.ReversesEntryId == e.Id),
                })
                .OrderBy(l => l.EntryDate).ThenBy(l => l.Id)
                .ToListAsync(cancellationToken))
            .ToLookup(l => l.ManagementTermId!.Value);
        return [.. terms.Select(t =>
        {
            var owed = 0L;
            var items = lines[t.Id].Select(l => new ManagerAccountLine(
                l.EntryId,
                l.EntryDate,
                (Contracts.Ledger.JournalEntryKind)(int)l.Kind,
                l.Description,
                (Contracts.Ledger.FundCode)(int)l.Fund,
                l.CreditRials,
                l.DebitRials,
                owed += l.CreditRials - l.DebitRials,
                l.Reimbursement,
                l.IsReversed)).ToList();
            return new ManagerAccount(
                t.Id,
                names.GetValueOrDefault(t.UserId)?.DisplayName,
                t.StartedAt,
                t.EndedAt,
                t.UserId == userId,
                withDetails.Contains(t.Id),
                owed,
                [.. items.GroupBy(l => l.Fund).Select(g => new FundAmount(g.Key, g.Sum(l => l.Paid - l.Reimbursed))).Where(a => a.Amount != 0).OrderBy(a => a.Fund)],
                items);
        })];
    }

    public async Task<Result<ReimbursementDetails>> GetAsync(long id, CancellationToken cancellationToken)
    {
        if (await db.ManagerReimbursements.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id, cancellationToken) is not { } reimbursement)
        {
            return new DomainError(ErrorCodes.NotFound);
        }

        var manager = await db.ManagementTerms.AsNoTracking().Where(t => t.Id == reimbursement.ManagementTermId).Select(t => t.UserId).SingleAsync(cancellationToken);
        var entry = await db.JournalEntries.AsNoTracking().SingleAsync(e => e.Id == reimbursement.JournalEntryId, cancellationToken);
        var amounts = await db.JournalLines.AsNoTracking().Where(l => l.JournalEntryId == entry.Id && l.DebitRials > 0)
            .Join(db.Funds, l => l.FundId, f => f.Id, (l, f) => new { f.Code, l.DebitRials })
            .ToListAsync(cancellationToken);
        var paidTo = await db.PaidTo.AsNoTracking().SingleOrDefaultAsync(p => p.Id == reimbursement.PaidToId, cancellationToken);
        var reversals = await treasury.ReversalsAsync([entry.Id], cancellationToken);
        return new ReimbursementDetails(
            id,
            reimbursement.ManagementTermId,
            (await users.FindAsync(manager, cancellationToken))?.DisplayName,
            reimbursement.Date,
            reimbursement.Amount.Rials,
            [.. amounts.OrderBy(a => a.Code).Select(a => new FundAmount((Contracts.Ledger.FundCode)(int)a.Code, a.DebitRials))],
            (Contracts.Treasury.MoneyAccountKind)(int)reimbursement.PaidFrom,
            paidTo is null ? null : payments.DescribePaidTo(paidTo),
            entry.Description,
            entry.Id,
            reversals.Values.SingleOrDefault());
    }

    /// <summary>Pays a manager back from the funds that owe them, at most what each owes, to details of their own.</summary>
    public async Task<Result<ReimbursementDetails>> ReimburseAsync(ReimburseManagerRequest input, Guid key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var errors = new List<DomainError>();
        var amounts = TreasuryPosting.Amounts(input.Amounts, errors);
        var note = TextRules.OptionalText(input.Note, JournalEntry.DescriptionMaxLength, "note", errors);
        var paidFrom = (MoneyAccountKind)(int)input.PaidFrom;
        if (!Enum.IsDefined(paidFrom))
        {
            errors.Add(new DomainError(TextRules.InvalidFormat, "paidFrom"));
        }
        else if (paidFrom == MoneyAccountKind.CashBox && input.PaymentDetailId is not null)
        {
            errors.Add(new DomainError(PeopleErrors.NotApplicable, "paymentDetailId"));
        }

        if (errors.Count > 0)
        {
            return Result.Failure<ReimbursementDetails>(errors);
        }

        var recorded = await idempotency.RunAsync(
            "treasury.manager_reimbursed", key, input, token => ReimburseAsync(input, amounts, note, paidFrom, token), cancellationToken);
        return recorded.IsSuccess ? await GetAsync(recorded.Value, cancellationToken) : Result.Failure<ReimbursementDetails>(recorded.Errors);
    }

    public async Task<Result<ReimbursementDetails>> ReverseAsync(long id, ReverseRecordRequest input, Guid key, CancellationToken cancellationToken)
    {
        var reversed = await treasury.ReverseAsync(db.ManagerReimbursements, "treasury.reimbursement_reversed", id, input, key, cancellationToken);
        return reversed.IsSuccess ? await GetAsync(id, cancellationToken) : Result.Failure<ReimbursementDetails>(reversed.Errors);
    }

    private async Task<Result<long>> ReimburseAsync(
        ReimburseManagerRequest input, List<(FundCode Fund, Money Amount)> amounts, string? note, MoneyAccountKind paidFrom, CancellationToken token)
    {
        if (input.Date > await treasury.TodayAsync(token))
        {
            return new DomainError(PeopleErrors.OutOfRange, "date");
        }

        var userId = request.UserId;
        var term = await db.ManagementTerms.AsNoTracking()
            .Where(t => input.ManagementTermId == null ? t.EndedAt == null && t.UserId == userId : t.Id == input.ManagementTermId)
            .Select(t => (long?)t.Id).SingleOrDefaultAsync(token);
        if (term is not { } termId)
        {
            return new DomainError(PeopleErrors.UnknownReference, "managementTermId");
        }

        // Also for cash: the details of the term say who is paid (R-0027 FR-6).
        var details = await db.PaymentDetails.AsNoTracking().Where(d => d.ManagementTermId == termId).ToListAsync(token);
        if (details.Count == 0)
        {
            return new DomainError(TreasuryErrors.ManagerPaymentDetailsRequired);
        }

        long? paidToId = null;
        if (paidFrom == MoneyAccountKind.Bank)
        {
            if (details.Find(d => input.PaymentDetailId is { } wanted ? d.Id == wanted : d.IsDefault) is not { } detail)
            {
                return new DomainError(PeopleErrors.UnknownReference, "paymentDetailId");
            }

            var paidTo = PaidTo.CopyOf(detail);
            db.PaidTo.Add(paidTo);
            await db.SaveAsync(token);
            paidToId = paidTo.Id;
        }

        await treasury.LockLimitsAsync(token);
        var reimbursement = ManagerReimbursement.Record(termId, input.Date, Money.Sum(amounts.Select(a => a.Amount)), paidFrom, paidToId);
        db.ManagerReimbursements.Add(reimbursement);
        var lines = amounts.SelectMany(a => new[]
        {
            JournalLineDraft.Debit(ChartOfAccounts.PayableToManager, a.Fund, a.Amount, managementTermId: termId),
            JournalLineDraft.Credit(paidFrom.LedgerAccount(), a.Fund, a.Amount),
        });
        var posted = await treasury.PostAsync(
            reimbursement, new JournalEntryDraft(input.Date, JournalEntryKind.Reimbursement, note ?? "", [.. lines]), "paidFrom", null, token);
        if (!posted.IsSuccess)
        {
            return Result.Failure<long>(posted.Errors);
        }

        var balances = await treasury.BalancesAsync(ChartOfAccounts.PayableToManager, termId, token);
        var over = amounts.FindIndex(a => balances.GetValueOrDefault(a.Fund) > 0);
        if (over >= 0)
        {
            return new DomainError(TreasuryErrors.MoreThanOwed, $"amounts[{over}].amount");
        }

        audit.Record("treasury.manager_reimbursed", nameof(ManagerReimbursement), reimbursement.Id, new
        {
            ManagementTermId = termId,
            reimbursement.Date,
            Amount = reimbursement.Amount.Rials,
            PaidFrom = paidFrom.ToString(),
            reimbursement.JournalEntryId,
        });
        await db.SaveAsync(token);
        return Result.Success(reimbursement.Id);
    }
}
