using System.Text.Json;
using BuildingHub.Application.Access;
using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Errors;
using BuildingHub.Contracts.People;
using BuildingHub.Contracts.Treasury;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.People;
using Microsoft.EntityFrameworkCore;
using BankNumberKind = BuildingHub.Contracts.People.BankNumberKind;
using DomainKind = BuildingHub.Domain.People.BankNumberKind;

namespace BuildingHub.Application.People;

/// <summary>
/// Where the building pays its providers and reimburses its managers (R-0027 FR-4, FR-6, FR-7, FR-9). Every change needs
/// a current TOTP code, is audited with the numbers masked and is shown to the auditor for 30 days. The endpoints allow
/// changes to the active manager only; the full numbers are for the active manager and the auditor.
/// </summary>
public sealed class PaymentDetails(
    IAppDb db,
    AuditLog audit,
    TotpStepUp totp,
    IRequestContext request,
    IUserAccounts users,
    IBankNumberProtector protector,
    TimeProvider clock)
{
    /// <summary>How long a change is shown to the auditor (R-0027 FR-7).</summary>
    public static readonly TimeSpan NoticeFor = TimeSpan.FromDays(30);

    public const string PartyDefaultIndex = "IX_PaymentDetail_Default_PartyId";
    public const string TermDefaultIndex = "IX_PaymentDetail_Default_ManagementTermId";

    private const string ActionPrefix = "payment_details.";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Whether the user sees whole numbers (FR-9).</summary>
    internal bool SeesNumbers => request.Roles.Contains(Domain.Access.Role.Manager) || request.Roles.Contains(Domain.Access.Role.Auditor);

    public Task<Result<IReadOnlyList<PaymentDetailItem>>> AddAsync(long? providerId, SavePaymentDetailRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return SaveAsync(
            providerId,
            input,
            (owner, details, detail) =>
            {
                var stored = protector.Protect(detail.Number);
                var added = owner.PartyId is { } partyId
                    ? PaymentDetail.ForParty(partyId, detail, stored)
                    : PaymentDetail.ForTerm(owner.TermId!.Value, detail, stored);
                db.PaymentDetails.Add(added);
                details.Add(added);
                return (added, PaymentDetailAction.Added, null);
            },
            cancellationToken);
    }

    public Task<Result<IReadOnlyList<PaymentDetailItem>>> UpdateAsync(long? providerId, long id, SavePaymentDetailRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return SaveAsync(
            providerId,
            input,
            (_, details, detail) =>
            {
                if (details.Find(d => d.Id == id) is not { } changed)
                {
                    return (null, PaymentDetailAction.Changed, null);
                }

                var before = Mask(changed);
                changed.Change(detail, protector.Protect(detail.Number));
                return (changed, PaymentDetailAction.Changed, before);
            },
            cancellationToken);
    }

    /// <summary>Makes a detail the one expenses use unless told otherwise.</summary>
    public Task<Result<IReadOnlyList<PaymentDetailItem>>> MakeDefaultAsync(long? providerId, long id, PaymentDetailCodeRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return ChangeAsync(
            providerId,
            input.TotpCode,
            async (owner, details, token) =>
            {
                if (details.Find(d => d.Id == id) is not { } detail)
                {
                    return PeopleResults.NotFound;
                }

                if (detail.IsDefault)
                {
                    return null;
                }

                var before = details.Find(d => d.IsDefault);
                await SetDefaultAsync(details, detail, token);
                Record(owner, detail, PaymentDetailAction.MadeDefault, before is null ? null : Mask(before), Mask(detail));
                return null;
            },
            cancellationToken);
    }

    /// <summary>Deletes a detail; payments made to it keep their copy (FR-5). The default goes only when it is the last,
    /// so the building never starts paying another account without the manager choosing it.</summary>
    public Task<Result<IReadOnlyList<PaymentDetailItem>>> DeleteAsync(long? providerId, long id, PaymentDetailCodeRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return ChangeAsync(
            providerId,
            input.TotpCode,
            (owner, details, _) =>
            {
                if (details.Find(d => d.Id == id) is not { } detail)
                {
                    return Task.FromResult<DomainError?>(PeopleResults.NotFound);
                }

                if (detail.IsDefault && details.Count > 1)
                {
                    return Task.FromResult<DomainError?>(new DomainError(PeopleErrors.PaymentDetailIsDefault));
                }

                db.PaymentDetails.Remove(detail);
                details.Remove(detail);
                Record(owner, detail, PaymentDetailAction.Deleted, Mask(detail), null);
                return Task.FromResult<DomainError?>(null);
            },
            cancellationToken);
    }

    /// <summary>The managers' own details by term, the latest first (FR-6, FR-9): the auditor and the administrator see
    /// every term, a manager and a past manager only theirs.</summary>
    public async Task<IReadOnlyList<ManagerPaymentDetails>> ListManagersAsync(CancellationToken cancellationToken)
    {
        var userId = request.UserId;
        var all = request.Roles.Contains(Domain.Access.Role.Auditor) || request.Roles.Contains(Domain.Access.Role.Administrator);
        var terms = await db.ManagementTerms.AsNoTracking()
            .Where(t => all || t.UserId == userId)
            .OrderByDescending(t => t.StartedAt).ThenByDescending(t => t.Id)
            .ToListAsync(cancellationToken);
        var ids = terms.Select(t => t.Id).ToList();
        var details = await db.PaymentDetails.AsNoTracking()
            .Where(d => d.ManagementTermId != null && ids.Contains(d.ManagementTermId.Value))
            .OrderBy(d => d.Id)
            .ToListAsync(cancellationToken);
        var described = (await DescribeAsync(details, cancellationToken)).ToDictionary(d => d.Id);
        var byTerm = details.ToLookup(d => d.ManagementTermId!.Value);
        var names = await users.FindManyAsync([.. terms.Select(t => t.UserId).Distinct()], cancellationToken);
        return [.. terms.Select(t => new ManagerPaymentDetails(
            t.Id,
            names.GetValueOrDefault(t.UserId)?.DisplayName,
            t.StartedAt,
            t.EndedAt,
            t.UserId == userId,
            [.. byTerm[t.Id].Select(d => described[d.Id])]))];
    }

    /// <summary>The changes of the last 30 days, the latest first (FR-7). They are read from the audit trail, which
    /// nobody can edit.</summary>
    public async Task<IReadOnlyList<PaymentDetailChange>> ListChangesAsync(CancellationToken cancellationToken)
    {
        var since = clock.GetUtcNow() - NoticeFor;
        var events = await db.AuditEvents.AsNoTracking()
            .Where(e => e.OccurredAt > since && e.EntityType == nameof(PaymentDetail))
            .OrderByDescending(e => e.Id)
            .Select(e => new { e.OccurredAt, e.UserId, e.Action, e.Changes })
            .ToListAsync(cancellationToken);
        var changes = events.Select(e => (Event: e, Change: JsonSerializer.Deserialize<AuditedChange>(e.Changes!, Json)!)).ToList();

        var partyIds = changes.Select(c => c.Change.PartyId).OfType<long>().Distinct().ToList();
        var parties = await db.Parties.AsNoTracking().Where(p => partyIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.DisplayName, cancellationToken);
        var termIds = changes.Select(c => c.Change.ManagementTermId).OfType<long>().Distinct().ToList();
        var terms = await db.ManagementTerms.AsNoTracking().Where(t => termIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.UserId, cancellationToken);
        var names = await users.FindManyAsync([.. events.Select(e => e.UserId).OfType<long>().Concat(terms.Values).Distinct()], cancellationToken);
        return [.. changes.Select(c => new PaymentDetailChange(
            c.Event.OccurredAt,
            c.Event.OccurredAt + NoticeFor,
            c.Event.UserId is { } by ? names.GetValueOrDefault(by)?.DisplayName : null,
            Enum.Parse<PaymentDetailAction>(c.Event.Action[ActionPrefix.Length..].Replace("_", "", StringComparison.Ordinal), ignoreCase: true),
            c.Change.PartyId,
            c.Change.PartyId is { } partyId
                ? parties.GetValueOrDefault(partyId)
                : terms.TryGetValue(c.Change.ManagementTermId ?? 0, out var manager) ? names.GetValueOrDefault(manager)?.DisplayName : null,
            c.Change.From,
            c.Change.To,
            c.Change.IsDefault))];
    }

    /// <summary>The details as the user may see them (FR-9): masked, or whole with the warnings of FR-7 and R-0020
    /// FR-3.</summary>
    internal async Task<IReadOnlyList<PaymentDetailItem>> DescribeAsync(IReadOnlyList<PaymentDetail> details, CancellationToken cancellationToken)
    {
        if (!SeesNumbers)
        {
            return [.. details.Select(d => Item(d, null, []))];
        }

        var numbers = details.ToDictionary(d => d, d => protector.Reveal(d.Value, d.IsEncrypted));
        var keys = numbers.Values.OfType<string>().SelectMany(protector.LookupKeys).Distinct().ToList();
        var same = await db.PaymentDetails.AsNoTracking().Where(d => keys.Contains(d.LookupKey)).ToListAsync(cancellationToken);

        var partyIds = same.Select(d => d.PartyId).OfType<long>().Distinct().ToList();
        var parties = await db.Parties.AsNoTracking().Where(p => partyIds.Contains(p.Id))
            .Select(p => new
            {
                p.Id,
                p.DisplayName,
                IsMember = p.PersonId != null
                    || db.Tenures.Any(t => t.ContactPartyId == p.Id || t.CoOwners.Any(c => c.PartyId == p.Id))
                    || db.RoleAssignments.Any(a => a.PartyId == p.Id),
            })
            .ToDictionaryAsync(p => p.Id, cancellationToken);
        var termIds = same.Concat(details).Select(d => d.ManagementTermId).OfType<long>().Distinct().ToList();
        var terms = await db.ManagementTerms.AsNoTracking().Where(t => termIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, cancellationToken);
        var managers = await users.FindManyAsync([.. terms.Values.Select(t => t.UserId).Distinct()], cancellationToken);
        return [.. details.Select(d => Item(d, numbers[d], SameAs(d)))];

        IReadOnlyList<SameNumberItem> SameAs(PaymentDetail detail)
        {
            if (numbers[detail] is not { } number)
            {
                return [];
            }

            var own = protector.LookupKeys(number);
            return [.. same
                .Where(d => d.Kind == detail.Kind && own.Contains(d.LookupKey) && !HasSameOwner(d, detail))
                .Select(d => d.PartyId is { } partyId
                    ? new SameNumberItem(parties[partyId].IsMember ? SameNumberOwner.Member : SameNumberOwner.Provider, partyId, parties[partyId].DisplayName)
                    : new SameNumberItem(
                        terms[d.ManagementTermId!.Value].IsOpen ? SameNumberOwner.Manager : SameNumberOwner.PastManager,
                        null,
                        managers.GetValueOrDefault(terms[d.ManagementTermId.Value].UserId)?.DisplayName))
                .Distinct()
                .OrderBy(s => s.Owner).ThenBy(s => s.PartyId)];
        }

        // Two terms of one manager may have the same account.
        bool HasSameOwner(PaymentDetail a, PaymentDetail b) => a.PartyId is not null || b.PartyId is not null
            ? a.PartyId == b.PartyId
            : terms[a.ManagementTermId!.Value].UserId == terms[b.ManagementTermId!.Value].UserId;
    }

    /// <summary>The number of a detail in a list, under the same rule.</summary>
    internal DefaultPaymentDetail DescribeDefault(PaymentDetail detail) =>
        new((BankNumberKind)detail.Kind, SeesNumbers ? protector.Reveal(detail.Value, detail.IsEncrypted) : null, detail.Last4);

    /// <summary>The number of a payment's copy of a detail, under the same rule (R-0027 FR-5, FR-9).</summary>
    internal PaidToItem DescribePaidTo(Domain.Treasury.PaidTo paidTo) => new(
        (BankNumberKind)paidTo.Kind,
        SeesNumbers ? protector.Reveal(paidTo.Value, paidTo.IsEncrypted) : null,
        paidTo.Last4,
        paidTo.BankName,
        paidTo.HolderName);

    /// <summary>Moves a merged record's details to the survivor, which keeps its own default. A number the survivor has
    /// too is dropped. The caller checked the TOTP code and saves.</summary>
    internal async Task MoveAsync(long fromPartyId, long toPartyId, CancellationToken cancellationToken)
    {
        var details = await db.PaymentDetails.Where(d => d.PartyId == fromPartyId || d.PartyId == toPartyId).OrderBy(d => d.Id).ToListAsync(cancellationToken);
        var kept = details.Where(d => d.PartyId == toPartyId).Select(d => (d.Kind, Number: protector.Reveal(d.Value, d.IsEncrypted))).ToHashSet();
        var hasDefault = kept.Count > 0;
        foreach (var detail in details.Where(d => d.PartyId == fromPartyId))
        {
            if (protector.Reveal(detail.Value, detail.IsEncrypted) is { } number && kept.Contains((detail.Kind, number)))
            {
                db.PaymentDetails.Remove(detail);
                continue;
            }

            detail.MoveToParty(toPartyId);
            detail.SetDefault(detail.IsDefault && !hasDefault);
            Record(new Owner(toPartyId, null), detail, PaymentDetailAction.Moved, null, Mask(detail));
        }
    }

    /// <summary>Checks the input, then adds or changes one detail of the owner with <paramref name="apply"/>, which
    /// returns it (null when there is none), what was done, and its number before.</summary>
    private async Task<Result<IReadOnlyList<PaymentDetailItem>>> SaveAsync(
        long? providerId,
        SavePaymentDetailRequest input,
        Func<Owner, List<PaymentDetail>, CheckedPaymentDetail, (PaymentDetail? Detail, PaymentDetailAction Action, MaskedNumber? Before)> apply,
        CancellationToken cancellationToken)
    {
        var check = PaymentDetail.Check((DomainKind)input.Kind, input.Number, input.BankName, input.HolderName);
        if (!check.IsSuccess)
        {
            return Result.Failure<IReadOnlyList<PaymentDetailItem>>(check.Errors);
        }

        return await ChangeAsync(
            providerId,
            input.TotpCode,
            async (owner, details, token) =>
            {
                var others = details.ToList();
                var (detail, action, before) = apply(owner, details, check.Value);
                if (detail is null)
                {
                    return PeopleResults.NotFound;
                }

                others.Remove(detail);
                var keys = protector.LookupKeys(check.Value.Number);
                if (others.Exists(d => d.Kind == detail.Kind && keys.Contains(d.LookupKey)))
                {
                    return new DomainError(PeopleErrors.Duplicate, "number");
                }

                if (detail.IsDefault && !input.IsDefault && others.Count > 0)
                {
                    return new DomainError(PeopleErrors.PaymentDetailIsDefault, "isDefault");
                }

                if (!detail.IsDefault && (input.IsDefault || others.Count == 0))
                {
                    await SetDefaultAsync(details, detail, token);
                }

                await db.SaveAsync(token);
                Record(owner, detail, action, before, Mask(detail));
                return null;
            },
            cancellationToken);
    }

    /// <summary>Runs <paramref name="change"/> on the details of the provider, or of the signed-in manager's own term
    /// when <paramref name="providerId"/> is null, after checking the code.</summary>
    private async Task<Result<IReadOnlyList<PaymentDetailItem>>> ChangeAsync(
        long? providerId,
        string? totpCode,
        Func<Owner, List<PaymentDetail>, CancellationToken, Task<DomainError?>> change,
        CancellationToken cancellationToken)
    {
        if (await totp.CheckAsync(totpCode, cancellationToken) is { } refused)
        {
            return refused;
        }

        try
        {
            return await db.InTransactionAsync(
                async token =>
                {
                    if (await FindOwnerAsync(providerId, token) is not { } owner)
                    {
                        return PeopleResults.NotFound;
                    }

                    var details = await db.PaymentDetails
                        .Where(d => d.PartyId == owner.PartyId && d.ManagementTermId == owner.TermId)
                        .OrderBy(d => d.Id)
                        .ToListAsync(token);
                    if (await change(owner, details, token) is { } error)
                    {
                        return error;
                    }

                    await db.SaveAsync(token);
                    return Result.Success(await DescribeAsync(details, token));
                },
                cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new DomainError(ErrorCodes.Conflict);
        }
        catch (DbUpdateException e) when (db.IsUniqueViolation(e, PartyDefaultIndex) || db.IsUniqueViolation(e, TermDefaultIndex))
        {
            // Another change made a default at the same moment.
            return new DomainError(ErrorCodes.Conflict);
        }
    }

    private async Task<Owner?> FindOwnerAsync(long? providerId, CancellationToken cancellationToken)
    {
        if (providerId is { } partyId)
        {
            return await db.PartyServiceCategories.AnyAsync(c => c.PartyId == partyId, cancellationToken) ? new Owner(partyId, null) : null;
        }

        var userId = request.UserId;
        var term = await db.ManagementTerms.AsNoTracking().Where(t => t.UserId == userId && t.EndedAt == null)
            .Select(t => (long?)t.Id).SingleOrDefaultAsync(cancellationToken);
        return term is null ? null : new Owner(null, term);
    }

    /// <summary>The old default is saved first: the database allows one at a time.</summary>
    private async Task SetDefaultAsync(List<PaymentDetail> details, PaymentDetail detail, CancellationToken cancellationToken)
    {
        if (details.Find(d => d.IsDefault) is { } before)
        {
            before.SetDefault(false);
            await db.SaveAsync(cancellationToken);
        }

        detail.SetDefault(true);
    }

    private void Record(Owner owner, PaymentDetail detail, PaymentDetailAction action, MaskedNumber? from, MaskedNumber? to) =>
        audit.Record(
            ActionPrefix + (action == PaymentDetailAction.MadeDefault ? "made_default" : action.ToString().ToLowerInvariant()),
            nameof(PaymentDetail),
            detail.Id,
            new AuditedChange(owner.PartyId, owner.TermId, from, to, detail.IsDefault));

    private static MaskedNumber Mask(PaymentDetail detail) => new((BankNumberKind)detail.Kind, detail.Last4);

    private static PaymentDetailItem Item(PaymentDetail detail, string? number, IReadOnlyList<SameNumberItem> sameAs) => new(
        detail.Id,
        (BankNumberKind)detail.Kind,
        number,
        detail.Last4,
        detail.BankName,
        detail.HolderName,
        detail.IsDefault,
        number is not null && !BankNumbers.HasValidCheckDigits(detail.Kind, number),
        sameAs);

    /// <summary>A provider's record or a manager's term; one of the two.</summary>
    private sealed record Owner(long? PartyId, long? TermId);

    /// <summary>What the audit trail keeps of a change: ids and masked numbers, no names.</summary>
    private sealed record AuditedChange(long? PartyId, long? ManagementTermId, MaskedNumber? From, MaskedNumber? To, bool IsDefault);
}
