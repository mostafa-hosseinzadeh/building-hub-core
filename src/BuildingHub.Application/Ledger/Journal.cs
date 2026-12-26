using System.Globalization;
using System.Linq.Expressions;
using BuildingHub.Application.Access;
using BuildingHub.Application.Audit;
using BuildingHub.Application.Buildings;
using BuildingHub.Application.Common;
using BuildingHub.Application.Treasury;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Errors;
using BuildingHub.Contracts.Ledger;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Ledger;
using BuildingHub.Domain.People;
using Microsoft.EntityFrameworkCore;
using FundCode = BuildingHub.Domain.Ledger.FundCode;
using Kind = BuildingHub.Domain.Ledger.JournalEntryKind;

namespace BuildingHub.Application.Ledger;

/// <summary>The filters of the journal list. <c>Search</c> is an entry number or a part of the description.
/// <c>BlockId</c> keeps the entries with a line of that block, <c>WholeBuilding</c> those with a line of no block (R-0028
/// FR-9).</summary>
public sealed record JournalFilter(
    long? FiscalYearId,
    Contracts.Ledger.JournalEntryKind? Kind,
    Contracts.Ledger.FundCode? Fund,
    string? AccountCode,
    string? Search,
    long? BlockId = null,
    bool WholeBuilding = false);

/// <summary>The journal (R-0007 FR-3, FR-9): lists and reads entries within the reader's data scope, and posts the
/// manager's adjusting entries and their reversals. A past manager reads the entries dated within their terms
/// (R-0004 FR-4, AC-2).</summary>
public sealed class Journal(IAppDb db, DataScopes scopes, LedgerPostingService posting, Idempotency idempotency, IUserAccounts users, AuditLog audit)
{
    /// <summary>Far more lines than a correction needs; it bounds the work of one request.</summary>
    public const int MaxLines = 100;

    /// <summary>Entries, the last posted first, or sorted by <c>number</c> or <c>date</c>.</summary>
    public async Task<Result<PagedList<JournalEntryItem>>> ListAsync(
        JournalFilter filter, string? sort, string? dir, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var parsed = ListQuery.Parse(sort, dir, page, pageSize, "number", "date");
        if (!parsed.IsSuccess)
        {
            return Result.Failure<PagedList<JournalEntryItem>>(parsed.Errors);
        }

        var query = parsed.Value;
        var visible = await VisibleAsync(cancellationToken);
        var entries = Filter(visible, filter);
        var total = await entries.CountAsync(cancellationToken);
        var sorted = query.Sort switch
        {
            "number" => query.Descending ? entries.OrderByDescending(e => e.Number).ThenByDescending(e => e.Id) : entries.OrderBy(e => e.Number).ThenBy(e => e.Id),
            "date" => query.Descending ? entries.OrderByDescending(e => e.EntryDate).ThenByDescending(e => e.Id) : entries.OrderBy(e => e.EntryDate).ThenBy(e => e.Id),
            _ => query.Descending ? entries.OrderByDescending(e => e.Id) : entries.OrderBy(e => e.Id),
        };
        var rows = await sorted.Skip(query.Skip).Take(query.PageSize)
            .Select(e => new
            {
                e.Id,
                e.FiscalYearId,
                e.Number,
                e.EntryDate,
                e.Kind,
                e.Description,
                Amount = e.Lines.Sum(l => l.DebitRials),
                Reverses = visible.Where(r => r.Id == e.ReversesEntryId).Select(r => new JournalEntryReference(r.Id, r.Number, r.EntryDate, r.Description)).FirstOrDefault(),
                IsReversed = visible.Any(r => r.ReversesEntryId == e.Id),
            })
            .ToListAsync(cancellationToken);
        return new PagedList<JournalEntryItem>(
            [.. rows.Select(r => new JournalEntryItem(
                r.Id, r.FiscalYearId, r.Number, r.EntryDate, (Contracts.Ledger.JournalEntryKind)(int)r.Kind, r.Description, r.Amount, r.Reverses, r.IsReversed))],
            query.Page,
            query.PageSize,
            total);
    }

    /// <summary>An entry with its lines and the entries it is linked to. Outside the reader's scope it is not found.</summary>
    public async Task<Result<JournalEntryDetails>> GetAsync(long id, CancellationToken cancellationToken)
    {
        var visible = await VisibleAsync(cancellationToken);
        var entry = await visible.Include(e => e.Lines).SingleOrDefaultAsync(e => e.Id == id, cancellationToken);
        if (entry is null)
        {
            return new DomainError(ErrorCodes.NotFound);
        }

        var year = await db.FiscalYears.AsNoTracking().SingleAsync(y => y.Id == entry.FiscalYearId, cancellationToken);
        var accounts = await db.Accounts.AsNoTracking().ToDictionaryAsync(a => a.Id, cancellationToken);
        var funds = await db.Funds.AsNoTracking().ToDictionaryAsync(f => f.Id, f => f.Code, cancellationToken);
        var blocks = await ShownBlocks.ByIdAsync(db, cancellationToken);
        var money = await MoneyAccountReferences.ByIdAsync(db, entry.Lines.Select(l => l.MoneyAccountId), cancellationToken);
        var apartments = await ApartmentsAsync(entry, blocks, cancellationToken);
        var postedBy = entry.PostedByUserId is { } userId ? (await users.FindAsync(userId, cancellationToken))?.DisplayName : null;
        var reversedBy = await ReferenceAsync(visible.Where(r => r.ReversesEntryId == id), cancellationToken);
        return new JournalEntryDetails(
            entry.Id,
            entry.FiscalYearId,
            year.Label,
            entry.Number,
            entry.EntryDate,
            (Contracts.Ledger.JournalEntryKind)(int)entry.Kind,
            entry.Description,
            entry.SourceType,
            entry.SourceId,
            postedBy,
            entry.PostedAt,
            entry.ReversesEntryId is { } reversed ? await ReferenceAsync(visible.Where(r => r.Id == reversed), cancellationToken) : null,
            reversedBy,
            entry.Kind == Kind.Adjusting && reversedBy is null,
            [.. entry.Lines
                .Select(l => (Line: l, Account: accounts[l.AccountId], Fund: funds[l.FundId]))
                .OrderBy(l => l.Fund).ThenBy(l => l.Line.Id)
                .Select(l => new JournalLineItem(
                    l.Account.Code,
                    l.Account.NameFa,
                    l.Account.NameEn,
                    (Contracts.Ledger.FundCode)(int)l.Fund,
                    l.Line.DebitRials,
                    l.Line.CreditRials,
                    l.Line.TenureId,
                    blocks.Find(l.Line.BlockId),
                    l.Line.MoneyAccountId is { } account ? money[account] : null,
                    l.Line.TenureId is { } tenure ? apartments.GetValueOrDefault(tenure) : null))]);
    }

    /// <summary>The apartment of each tenure an entry has lines of.</summary>
    private async Task<Dictionary<long, JournalLineApartment>> ApartmentsAsync(JournalEntry entry, ShownBlocks blocks, CancellationToken cancellationToken)
    {
        var ids = entry.Lines.Select(l => l.TenureId).OfType<long>().Distinct().ToList();
        if (ids.Count == 0)
        {
            return [];
        }

        var tenures = await db.Tenures.AsNoTracking().Where(t => ids.Contains(t.Id))
            .Join(db.Apartments.AsNoTracking(), t => t.ApartmentId, a => a.Id, (t, a) => new { t.Id, t.Kind, ApartmentId = a.Id, a.Number, a.BlockId })
            .ToListAsync(cancellationToken);
        return tenures.ToDictionary(
            t => t.Id, t => new JournalLineApartment(t.ApartmentId, ApartmentLabel.Of(blocks.Find(t.BlockId)?.Name, t.Number), (Contracts.People.TenureKind)(int)t.Kind));
    }

    /// <summary>Posts the manager's adjusting entry (FR-9). The accounts that forms of their own keep equal to their
    /// records are refused by line.</summary>
    public async Task<Result<JournalEntryDetails>> PostAdjustingAsync(PostAdjustingEntryRequest input, Guid key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var draft = await DraftAsync(input, cancellationToken);
        return draft.IsSuccess
            ? await idempotency.RunAsync(
                "ledger.entry_post",
                key,
                input,
                async token =>
                {
                    var posted = await posting.PostAsync(draft.Value, token);
                    if (!posted.IsSuccess)
                    {
                        return Result.Failure<JournalEntryDetails>(posted.Errors);
                    }

                    audit.Record("ledger.entry_posted", nameof(JournalEntry), posted.Value.Id, new
                    {
                        posted.Value.Number,
                        Date = posted.Value.EntryDate,
                        Kind = posted.Value.Kind.ToString(),
                        Amount = posted.Value.Lines.Sum(l => l.DebitRials),
                    });
                    await db.SaveAsync(token);
                    return await GetAsync(posted.Value.Id, token);
                },
                cancellationToken)
            : Result.Failure<JournalEntryDetails>(draft.Errors);
    }

    /// <summary>Reverses an adjusting entry once, with a reason (FR-3, AC-2): a new entry with debit and credit
    /// swapped. Both stay in the journal, linked.</summary>
    public async Task<Result<JournalEntryDetails>> ReverseAsync(long id, ReverseEntryRequest input, Guid key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var errors = new List<DomainError>();
        var reason = TextRules.RequiredText(input.Reason, JournalEntry.DescriptionMaxLength, "reason", errors);
        if (errors.Count > 0)
        {
            return Result.Failure<JournalEntryDetails>(errors);
        }

        try
        {
            return await idempotency.RunAsync(
                "ledger.entry_reverse", key, new { id, input.Date, reason }, token => ReverseAsync(id, input.Date, reason, token), cancellationToken);
        }
        catch (DbUpdateException e) when (posting.IsReversedMeanwhile(e))
        {
            return new DomainError(LedgerErrors.AlreadyReversed);
        }
    }

    private async Task<Result<JournalEntryDetails>> ReverseAsync(long id, DateOnly date, string reason, CancellationToken token)
    {
        var entry = await db.JournalEntries.AsNoTracking().SingleOrDefaultAsync(e => e.Id == id, token);
        if (entry is null)
        {
            return new DomainError(ErrorCodes.NotFound);
        }

        if (entry.Kind != Kind.Adjusting)
        {
            return new DomainError(LedgerErrors.EntryNotReversible);
        }

        var posted = await posting.ReverseAsync(id, date, reason, token);
        if (!posted.IsSuccess)
        {
            return Result.Failure<JournalEntryDetails>(posted.Errors);
        }

        audit.Record("ledger.entry_reversed", nameof(JournalEntry), id, new
        {
            entry.Number,
            ReversalId = posted.Value.Id,
            ReversalNumber = posted.Value.Number,
            Date = date,
            Reason = reason,
        });
        await db.SaveAsync(token);
        return await GetAsync(posted.Value.Id, token);
    }

    private async Task<Result<JournalEntryDraft>> DraftAsync(PostAdjustingEntryRequest input, CancellationToken cancellationToken)
    {
        var lines = input.Lines ?? [];
        if (lines.Count > MaxLines)
        {
            return new DomainError(PeopleErrors.OutOfRange, "lines");
        }

        var accounts = await db.Accounts.AsNoTracking().ToDictionaryAsync(a => a.Code, cancellationToken);
        var blocks = await db.Blocks.AsNoTracking().Select(b => b.Id).ToListAsync(cancellationToken);
        var errors = new List<DomainError>();
        var drafts = new List<JournalLineDraft>();
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            if (line?.AccountCode is null)
            {
                errors.Add(new DomainError(TextRules.Required, $"lines[{i}].accountCode"));
                continue;
            }

            if (accounts.GetValueOrDefault(line.AccountCode) is { } account && !ChartOfAccounts.AllowsAdjusting(account))
            {
                errors.Add(new DomainError(LedgerErrors.AccountNotAllowed, $"lines[{i}].accountCode"));
            }

            if (!Enum.IsDefined(line.Fund))
            {
                errors.Add(new DomainError(TextRules.InvalidFormat, $"lines[{i}].fund"));
            }

            if (line.BlockId is { } blockId && !blocks.Contains(blockId))
            {
                errors.Add(new DomainError(PeopleErrors.UnknownReference, $"lines[{i}].blockId"));
            }

            if (line.Debit < 0 || line.Credit < 0 || (line.Debit > 0) == (line.Credit > 0))
            {
                errors.Add(new DomainError(ErrorCodes.MustBePositive, $"lines[{i}].debit"));
                continue;
            }

            var isDebit = line.Debit > 0;
            drafts.Add(new JournalLineDraft(line.AccountCode, (FundCode)(int)line.Fund, isDebit, Money.FromRials(isDebit ? line.Debit : line.Credit), BlockId: line.BlockId));
        }

        var draft = new JournalEntryDraft(input.Date, Kind.Adjusting, input.Reason ?? "", drafts);
        if (errors.Count == 0)
        {
            errors.AddRange(draft.Validate().Select(e => e.Field == "description" ? e with { Field = "reason" } : e));
        }

        return errors.Count == 0 ? draft : Result.Failure<JournalEntryDraft>(errors);
    }

    private IQueryable<JournalEntry> Filter(IQueryable<JournalEntry> entries, JournalFilter filter)
    {
        if (filter.FiscalYearId is { } year)
        {
            entries = entries.Where(e => e.FiscalYearId == year);
        }

        if (filter.Kind is { } wanted)
        {
            var kind = (Kind)(int)wanted;
            entries = entries.Where(e => e.Kind == kind);
        }

        // Fund, account and block are looked for on the same line.
        var accountCode = string.IsNullOrWhiteSpace(filter.AccountCode) ? null : filter.AccountCode.Trim();
        if (filter.Fund is not null || accountCode is not null || filter.BlockId is not null || filter.WholeBuilding)
        {
            var fund = (FundCode?)(int?)filter.Fund;
            var (block, wholeBuilding) = (filter.BlockId, filter.WholeBuilding);
            entries = entries.Where(e => e.Lines.Any(l =>
                (fund == null || db.Funds.Any(f => f.Id == l.FundId && f.Code == fund))
                && (accountCode == null || db.Accounts.Any(a => a.Id == l.AccountId && a.Code == accountCode))
                && (block == null || l.BlockId == block)
                && (!wholeBuilding || l.BlockId == null)));
        }

        var text = PersianText.SearchPhrase(filter.Search);
        if (text.Length > 0)
        {
            var number = long.TryParse(AccountRules.NormalizeCode(text), NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : (long?)null;
            entries = entries.Where(e => e.Number == number || e.Description.Replace(PersianText.HalfSpace, " ").Contains(text));
        }

        return entries;
    }

    private async Task<IQueryable<JournalEntry>> VisibleAsync(CancellationToken cancellationToken)
    {
        var entries = db.JournalEntries.AsNoTracking();
        var scope = await scopes.GetAsync(cancellationToken);
        if (scope.All)
        {
            return entries;
        }

        Expression<Func<JournalEntry, bool>> within = e => false;
        foreach (var term in scope.Terms)
        {
            var (from, to) = (term.From, term.To ?? DateOnly.MaxValue);
            within = within.Or(e => e.EntryDate >= from && e.EntryDate <= to);
        }

        return entries.Where(within);
    }

    private static Task<JournalEntryReference?> ReferenceAsync(IQueryable<JournalEntry> entries, CancellationToken cancellationToken) =>
        entries.Select(r => new JournalEntryReference(r.Id, r.Number, r.EntryDate, r.Description)).SingleOrDefaultAsync(cancellationToken);
}
