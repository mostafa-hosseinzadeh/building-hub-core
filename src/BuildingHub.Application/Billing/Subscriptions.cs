using System.Globalization;
using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Application.Files;
using BuildingHub.Application.Support;
using BuildingHub.Application.Tenancy;
using BuildingHub.Contracts.Billing;
using BuildingHub.Contracts.Common;
using BuildingHub.Contracts.Files;
using BuildingHub.Domain.Billing;
using BuildingHub.Domain.Calendar;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Support;
using Microsoft.EntityFrameworkCore;
using ClaimState = BuildingHub.Domain.Billing.ClaimState;
using MonthBasis = BuildingHub.Domain.Billing.MonthBasis;
using PeriodKind = BuildingHub.Domain.Billing.PeriodKind;

namespace BuildingHub.Application.Billing;

/// <summary>
/// Building subscriptions (R-0026; step T.5). The manager, in the building of the request, sees the subscription and
/// registers payment claims, each opening a ticket of the category <c>Subscription</c> (FR-4, FR-6). The administrator,
/// outside any building, sets the installation's settings and prices (FR-1 to FR-3, FR-7), one building's requirement
/// and trial, and accepts, rejects or asks about claims (FR-5), each written into the claim's ticket, audited in the
/// building's chain and told to its managers. Nothing here touches the building's ledger (FR-9, AC-4).
/// </summary>
public sealed class Subscriptions(
    IAppDb db,
    BillingStatus billing,
    AuditLog audit,
    TenantScope scope,
    IRequestContext request,
    SupportNotices notices,
    StoredFiles files,
    TimeProvider clock)
{
    /// <summary>The filtered unique index allowing one open claim per building.</summary>
    public const string OpenClaimIndex = "IX_SubscriptionClaim_Open";

    /// <summary>The <c>state</c> filter meaning submitted or waiting for information.</summary>
    public const string Open = "open";

    // The manager's side, in the building of the request.

    public async Task<SubscriptionResponse> GetAsync(CancellationToken cancellationToken)
    {
        var tenantId = scope.TenantId!.Value;
        var settings = await billing.SettingsAsync(cancellationToken);
        var subscription = await billing.SubscriptionAsync(tenantId, tracked: false, cancellationToken);
        var apartments = await billing.ActiveApartmentsAsync(tenantId, cancellationToken);
        var today = billing.Today;
        var status = subscription.Evaluate(settings, apartments, today);
        var start = NextStart(status.CoveredThrough ?? Cover(subscription), today);
        var prices = await PricesOnAsync(start, cancellationToken);
        var offers = prices.Values.Where(p => p.Offered).OrderBy(p => p.Kind).Select(p => new SubscriptionOffer(
            (Contracts.Billing.PeriodKind)(int)p.Kind,
            p.PricePerApartmentMonth.Rials,
            p.Fee(apartments).Rials,
            start,
            BillingCalendar.LastDay(settings.MonthBasis, start, BillingCalendar.Months(p.Kind)))).ToList();
        var (claims, periods) = await HistoryAsync(tenantId, cancellationToken);
        return new SubscriptionResponse(
            BillingStatus.Item(status),
            (Contracts.Billing.MonthBasis)(int)settings.MonthBasis,
            apartments,
            offers,
            claims,
            periods,
            Deposit(settings));
    }

    /// <summary>Registers the manager's claim with its ticket (FR-4). The fee comes from the price in effect on the
    /// day the period would start and the active apartments today (FR-1). One claim at a time is open.</summary>
    public async Task<Result<SubscriptionClaimItem>> RegisterClaimAsync(RegisterSubscriptionClaimRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (!Enum.IsDefined(input.Kind))
        {
            return new DomainError(TextRules.InvalidFormat, "kind");
        }

        var checkErrors = SubscriptionClaim.Check(input.Amount, input.PaidOn, input.Reference, input.Note, billing.Today);
        if (checkErrors.Count > 0)
        {
            return Result.Failure<SubscriptionClaimItem>(checkErrors);
        }

        try
        {
            var registered = await db.InTransactionAsync(token => RegisterInTransactionAsync(input, token), cancellationToken);
            return await AfterAsync(registered, cancellationToken);
        }
        catch (DbUpdateException e) when (db.IsUniqueViolation(e, OpenClaimIndex))
        {
            notices.Reset();
            return new DomainError(BillingErrors.ClaimAlreadyOpen);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another record took the receipt file at the same moment.
            notices.Reset();
            return new DomainError(Contracts.Errors.ErrorCodes.Conflict);
        }
    }

    // The administrator's side, outside any building.

    public async Task<BillingSettingsResponse> GetSettingsAsync(CancellationToken cancellationToken) =>
        await DescribeAsync(await billing.SettingsAsync(cancellationToken), cancellationToken);

    public Task<Result<BillingSettingsResponse>> UpdateSettingsAsync(UpdateBillingSettingsRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return db.InTransactionAsync<BillingSettingsResponse>(
            async token =>
            {
                var settings = await db.BillingSettings.SingleAsync(token);
                var updated = settings.Update(
                    input.SubscriptionRequired, input.TrialDays, input.GraceDays, input.FreeBelowApartments, input.DepositIban, input.DepositAccountHolder);
                if (!updated.IsSuccess)
                {
                    return Result.Failure<BillingSettingsResponse>(updated.Errors);
                }

                audit.Record("billing.settings_changed", nameof(BillingSettings), settings.Id, new
                {
                    settings.SubscriptionRequired,
                    settings.TrialDays,
                    settings.GraceDays,
                    settings.FreeBelowApartments,
                    settings.DepositIban,
                    settings.DepositAccountHolder,
                });
                await db.SaveAsync(token);
                return await DescribeAsync(settings, token);
            },
            cancellationToken);
    }

    /// <summary>Sets one kind's price from tomorrow on (FR-1); a second change on the same day replaces the first.</summary>
    public async Task<Result<BillingSettingsResponse>> SetPriceAsync(SetSubscriptionPriceRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var kind = (PeriodKind)(int)input.Kind;
        var userId = request.UserId!.Value;
        var from = billing.Today.AddDays(1);
        var check = SubscriptionPrice.Set(kind, input.PricePerApartmentMonth, input.Offered, from, userId);
        if (!check.IsSuccess)
        {
            return Result.Failure<BillingSettingsResponse>(check.Errors);
        }

        return await db.InTransactionAsync<BillingSettingsResponse>(
            async token =>
            {
                var price = await db.SubscriptionPrices.SingleOrDefaultAsync(p => p.Kind == kind && p.EffectiveFrom == from, token);
                if (price is null)
                {
                    db.SubscriptionPrices.Add(SubscriptionPrice.Set(kind, input.PricePerApartmentMonth, input.Offered, from, userId).Value);
                }
                else
                {
                    price.Change(input.PricePerApartmentMonth, input.Offered, userId);
                }

                audit.Record("billing.price_set", nameof(SubscriptionPrice), kind.ToString(), new
                {
                    Kind = kind.ToString(),
                    input.PricePerApartmentMonth,
                    input.Offered,
                    EffectiveFrom = from,
                });
                await db.SaveAsync(token);
                return await DescribeAsync(await billing.SettingsAsync(token), token);
            },
            cancellationToken);
    }

    /// <summary>Every building's claims, newest first, filtered by state (a state name or <see cref="Open"/>) and
    /// building.</summary>
    public async Task<Result<PagedList<SubscriptionClaimItem>>> ListClaimsAsync(string? state, long? buildingId, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var query = ListQuery.Parse(null, null, page, pageSize);
        var errors = new List<DomainError>(query.Errors);
        IReadOnlyList<ClaimState>? states = null;
        if (string.Equals(state, Open, StringComparison.OrdinalIgnoreCase))
        {
            states = [ClaimState.Submitted, ClaimState.NeedsInformation];
        }
        else if (state is not null)
        {
            if (state.Length > 0 && !char.IsAsciiDigit(state[0]) && Enum.TryParse<ClaimState>(state, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed))
            {
                states = [parsed];
            }
            else
            {
                errors.Add(new DomainError(TextRules.InvalidFormat, "state"));
            }
        }

        if (errors.Count > 0)
        {
            return Result.Failure<PagedList<SubscriptionClaimItem>>(errors);
        }

        var claims = db.SubscriptionClaims.IgnoreQueryFilters().AsNoTracking();
        if (states is not null)
        {
            claims = claims.Where(c => states.Contains(c.State));
        }

        if (buildingId is { } id)
        {
            claims = claims.Where(c => c.TenantId == id);
        }

        var total = await claims.CountAsync(cancellationToken);
        var items = await claims.OrderByDescending(c => c.RegisteredAt).ThenByDescending(c => c.Id)
            .Skip(query.Value.Skip).Take(query.Value.PageSize).ToListAsync(cancellationToken);
        return new PagedList<SubscriptionClaimItem>(await ItemsAsync(items, cancellationToken), query.Value.Page, query.Value.PageSize, total);
    }

    public async Task<Result<BuildingSubscriptionResponse>> GetBuildingAsync(long buildingId, CancellationToken cancellationToken)
    {
        if (!await db.Tenants.AsNoTracking().AnyAsync(t => t.Id == buildingId, cancellationToken))
        {
            return new DomainError(Contracts.Errors.ErrorCodes.NotFound);
        }

        return await DescribeBuildingAsync(buildingId, cancellationToken);
    }

    /// <summary>Requires a subscription of one building, frees it, or lets it follow the installation (FR-2).</summary>
    public Task<Result<BuildingSubscriptionResponse>> SetRequirementAsync(long buildingId, SetSubscriptionRequirementRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return ChangeBuildingAsync(
            buildingId,
            (subscription, _) =>
            {
                subscription.SetRequired(input.Required);
                return Result.Success(true);
            },
            "billing.requirement_set",
            s => new { s.Required },
            cancellationToken);
    }

    /// <summary>Lengthens or shortens one building's trial (FR-3).</summary>
    public Task<Result<BuildingSubscriptionResponse>> SetTrialEndAsync(long buildingId, SetTrialEndRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return ChangeBuildingAsync(
            buildingId,
            (subscription, today) => subscription.SetTrialEnd(input.TrialEndsOn, today),
            "billing.trial_set",
            s => new { s.TrialStartedOn, s.TrialEndsOn },
            cancellationToken);
    }

    /// <summary>Accepts a claim (FR-5, AC-3): the period starts on the later of the claim's start and the day after the
    /// building's current trial or period, and the ticket is resolved.</summary>
    public Task<Result<SubscriptionClaimItem>> AcceptAsync(long claimId, SubscriptionClaimDecisionRequest? input, CancellationToken cancellationToken) =>
        DecideAsync(claimId, input?.Message, ClaimDecision.Accept, cancellationToken);

    /// <summary>Rejects a claim with a reason, which goes into the ticket; the ticket is resolved (FR-5).</summary>
    public Task<Result<SubscriptionClaimItem>> RejectAsync(long claimId, SubscriptionClaimDecisionRequest input, CancellationToken cancellationToken) =>
        DecideAsync(claimId, input?.Message, ClaimDecision.Reject, cancellationToken);

    /// <summary>Asks the manager for more in the claim's ticket (FR-5); the claim stays open.</summary>
    public Task<Result<SubscriptionClaimItem>> RequestInformationAsync(long claimId, SubscriptionClaimDecisionRequest input, CancellationToken cancellationToken) =>
        DecideAsync(claimId, input?.Message, ClaimDecision.Ask, cancellationToken);

    /// <summary>The claim of a ticket, for the ticket's page.</summary>
    public static SubscriptionClaimItem Item(SubscriptionClaim claim, string? route, string name, long? periodId, IReadOnlyDictionary<long, FileItem> receipts)
    {
        ArgumentNullException.ThrowIfNull(claim);
        ArgumentNullException.ThrowIfNull(receipts);
        return new SubscriptionClaimItem(
            claim.Id,
            claim.TenantId,
            route,
            name,
            (Contracts.Billing.PeriodKind)(int)claim.Kind,
            claim.ApartmentCount,
            claim.PricePerApartmentMonth.Rials,
            claim.Fee.Rials,
            claim.Amount.Rials,
            claim.PaidOn,
            claim.Reference,
            claim.Note,
            claim.RegisteredOn,
            claim.RegisteredAt,
            claim.TicketId,
            (Contracts.Billing.ClaimState)(int)claim.State,
            claim.DecidedAt,
            claim.Reason,
            periodId,
            claim.ReceiptFileId is { } receipt ? receipts[receipt] : null);
    }

    /// <summary>A date in the installation's month basis, as the receipt and the notices show it.</summary>
    public static string FormatDate(MonthBasis basis, DateOnly date) =>
        basis == MonthBasis.Jalali && SolarHijriCalendar.IsSupported(date)
            ? SolarHijriCalendar.FromGregorian(date).ToString()
            : date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>The last day the building is covered by its trial or periods, from its own row.</summary>
    internal static DateOnly? Cover(Subscription subscription) =>
        subscription.TrialEndsOn is { } trial && (subscription.PaidThrough is not { } paid || trial > paid) ? trial : subscription.PaidThrough;

    private static DateOnly NextStart(DateOnly? coveredThrough, DateOnly today) =>
        coveredThrough is { } covered && covered >= today ? covered.AddDays(1) : today;

    private async Task<Result<SubscriptionClaimItem>> RegisterInTransactionAsync(RegisterSubscriptionClaimRequest input, CancellationToken token)
    {
        notices.Reset();
        var tenantId = scope.TenantId!.Value;
        if (await db.SubscriptionClaims.AnyAsync(c => c.State == ClaimState.Submitted || c.State == ClaimState.NeedsInformation, token))
        {
            return new DomainError(BillingErrors.ClaimAlreadyOpen);
        }

        var settings = await billing.SettingsAsync(token);
        var subscription = await billing.SubscriptionAsync(tenantId, tracked: false, token);
        var apartments = await billing.ActiveApartmentsAsync(tenantId, token);
        var today = billing.Today;
        var start = NextStart(subscription.Evaluate(settings, apartments, today).CoveredThrough ?? Cover(subscription), today);
        var kind = (PeriodKind)(int)input.Kind;
        if (!(await PricesOnAsync(start, token)).TryGetValue(kind, out var price) || !price.Offered)
        {
            return new DomainError(BillingErrors.PeriodNotOffered);
        }

        var userId = request.UserId!.Value;
        var now = clock.GetUtcNow();
        var persian = true;
        var subject = SupportNotices.Text(persian, "ClaimTicketSubject", SupportNotices.Text(persian, "Period" + kind));
        var ticket = Ticket.Open(TicketCategory.Subscription, subject, userId, now).Value;
        db.Tickets.Add(ticket);
        await db.SaveAsync(token);

        var linked = await files.LinkAsync(input.ReceiptFileId is { } id ? [id] : null, "receiptFileId", 1, imagesOnly: false, token);
        if (!linked.IsSuccess)
        {
            return Result.Failure<SubscriptionClaimItem>(linked.Errors);
        }

        var claimed = SubscriptionClaim.Register(price, apartments, input.Amount, input.PaidOn, input.Reference, input.Note, ticket.Id, userId, today, now, linked.Value.SingleOrDefault()?.Id);
        if (!claimed.IsSuccess)
        {
            return Result.Failure<SubscriptionClaimItem>(claimed.Errors);
        }

        var claim = claimed.Value;
        db.SubscriptionClaims.Add(claim);
        var body = SupportNotices.Text(
            persian,
            "ClaimTicketBody",
            SupportNotices.Text(persian, "Period" + kind),
            Rials(claim.Fee),
            Rials(claim.Amount),
            FormatDate(settings.MonthBasis, claim.PaidOn),
            claim.Reference);
        if (claim.Note is not null)
        {
            body += "\n\n" + claim.Note;
        }

        db.TicketMessages.Add(TicketMessage.Write(ticket.Id, userId, false, body[..Math.Min(body.Length, TicketMessage.BodyMaxLength)], now).Value);
        await db.SaveAsync(token);
        audit.Record("billing.claim_registered", nameof(SubscriptionClaim), claim.Id, new
        {
            Kind = kind.ToString(),
            claim.ApartmentCount,
            Fee = claim.Fee.Rials,
            Amount = claim.Amount.Rials,
            claim.PaidOn,
            claim.TicketId,
            claim.ReceiptFileId,
        });
        await notices.NotifyAsync(await notices.AdministratorsAsync(null, token), "TicketSubject", [ticket.Id], "TicketOpened", [ticket.Id, ticket.Category], token);
        await db.SaveAsync(token);
        var (route, name) = await BuildingAsync(tenantId, token);
        return Item(claim, route, name, null, await ReceiptsAsync([claim], token));
    }

    private enum ClaimDecision
    {
        Accept,
        Reject,
        Ask,
    }

    private async Task<Result<SubscriptionClaimItem>> DecideAsync(long claimId, string? message, ClaimDecision decision, CancellationToken cancellationToken)
    {
        try
        {
            var decided = await db.InTransactionAsync(token => DecideInTransactionAsync(claimId, message, decision, token), cancellationToken);
            return await AfterAsync(decided, cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another administrator decided, or the building's subscription changed, at the same moment.
            notices.Reset();
            return new DomainError(Contracts.Errors.ErrorCodes.Conflict);
        }
    }

    private async Task<Result<SubscriptionClaimItem>> DecideInTransactionAsync(long claimId, string? message, ClaimDecision decision, CancellationToken token)
    {
        notices.Reset();
        var claim = await db.SubscriptionClaims.IgnoreQueryFilters().SingleOrDefaultAsync(c => c.Id == claimId, token);
        if (claim is null)
        {
            return new DomainError(Contracts.Errors.ErrorCodes.NotFound);
        }

        if (!claim.IsOpen)
        {
            return new DomainError(BillingErrors.ClaimNotOpen);
        }

        var userId = request.UserId!.Value;
        var now = clock.GetUtcNow();
        TicketMessage? written = null;
        if (decision != ClaimDecision.Accept || !string.IsNullOrWhiteSpace(message))
        {
            var write = TicketMessage.Write(claim.TicketId, userId, true, message, now, decision == ClaimDecision.Reject ? "reason" : "message");
            if (!write.IsSuccess)
            {
                return Result.Failure<SubscriptionClaimItem>(write.Errors);
            }

            written = write.Value;
        }

        using (scope.Visit(claim.TenantId))
        {
            var ticket = await db.Tickets.SingleAsync(t => t.Id == claim.TicketId, token);
            SubscriptionPeriod? period = null;
            string notice;
            object[] values;
            var settings = await billing.SettingsAsync(token);
            switch (decision)
            {
                case ClaimDecision.Accept:
                    await billing.StartTrialIfDueAsync(claim.TenantId, token);
                    var subscription = await db.Subscriptions.SingleOrDefaultAsync(token);
                    if (subscription is null)
                    {
                        subscription = Subscription.Create();
                        db.Subscriptions.Add(subscription);
                    }

                    period = SubscriptionPeriod.For(claim, Cover(subscription), settings.MonthBasis, userId, now);
                    db.SubscriptionPeriods.Add(period);
                    subscription.CoverThrough(period.EndsOn);
                    claim.Accept(userId, now);
                    notice = "ClaimAccepted";
                    values = [ticket.Id, FormatDate(settings.MonthBasis, period.StartsOn), FormatDate(settings.MonthBasis, period.EndsOn)];
                    break;
                case ClaimDecision.Reject:
                    var rejected = claim.Reject(userId, now, message);
                    if (!rejected.IsSuccess)
                    {
                        return Result.Failure<SubscriptionClaimItem>(rejected.Errors);
                    }

                    notice = "ClaimRejected";
                    values = [ticket.Id];
                    break;
                default:
                    claim.RequestInformation();
                    notice = "ClaimNeedsInformation";
                    values = [ticket.Id];
                    break;
            }

            if (written is not null)
            {
                db.TicketMessages.Add(written);
            }

            // The manager may have closed the ticket; the message still joins its thread.
            if (ticket.IsActive)
            {
                _ = decision == ClaimDecision.Ask ? ticket.Reply(true, now) : ticket.Resolve(now);
                ticket.MarkRead(byAdministrator: true);
            }

            await db.SaveAsync(token);
            audit.Record(
                decision switch
                {
                    ClaimDecision.Accept => "billing.claim_accepted",
                    ClaimDecision.Reject => "billing.claim_rejected",
                    _ => "billing.claim_information_requested",
                },
                nameof(SubscriptionClaim),
                claim.Id,
                new { State = claim.State.ToString(), PeriodId = period?.Id, period?.StartsOn, period?.EndsOn, claim.TicketId });
            await notices.NotifyAsync(await notices.ManagersAsync(claim.TenantId, null, token), "SubscriptionSubject", [], notice, values, token);
            await db.SaveAsync(token);
            var (route, name) = await BuildingAsync(claim.TenantId, token);
            return Item(claim, route, name, period?.Id, await ReceiptsAsync([claim], token));
        }
    }

    private async Task<Result<BuildingSubscriptionResponse>> ChangeBuildingAsync(
        long buildingId,
        Func<Subscription, DateOnly, Result<bool>> change,
        string action,
        Func<Subscription, object> changes,
        CancellationToken cancellationToken)
    {
        try
        {
            return await db.InTransactionAsync<BuildingSubscriptionResponse>(
                async token =>
                {
                    if (!await db.Tenants.AnyAsync(t => t.Id == buildingId, token))
                    {
                        return new DomainError(Contracts.Errors.ErrorCodes.NotFound);
                    }

                    using (scope.Visit(buildingId))
                    {
                        var subscription = await db.Subscriptions.SingleOrDefaultAsync(token);
                        if (subscription is null)
                        {
                            subscription = Subscription.Create();
                            db.Subscriptions.Add(subscription);
                        }

                        var changed = change(subscription, billing.Today);
                        if (!changed.IsSuccess)
                        {
                            return Result.Failure<BuildingSubscriptionResponse>(changed.Errors);
                        }

                        await db.SaveAsync(token);
                        audit.Record(action, nameof(Subscription), subscription.Id, changes(subscription));
                        await db.SaveAsync(token);
                    }

                    return await DescribeBuildingAsync(buildingId, token);
                },
                cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new DomainError(Contracts.Errors.ErrorCodes.Conflict);
        }
    }

    private async Task<BuildingSubscriptionResponse> DescribeBuildingAsync(long buildingId, CancellationToken token)
    {
        var settings = await billing.SettingsAsync(token);
        var subscription = await billing.SubscriptionAsync(buildingId, tracked: false, token);
        var apartments = await billing.ActiveApartmentsAsync(buildingId, token);
        var (claims, periods) = await HistoryAsync(buildingId, token);
        var (route, name) = await BuildingAsync(buildingId, token);
        return new BuildingSubscriptionResponse(
            buildingId,
            route,
            name,
            subscription.Required,
            apartments,
            BillingStatus.Item(subscription.Evaluate(settings, apartments, billing.Today)),
            claims,
            periods);
    }

    private async Task<(IReadOnlyList<SubscriptionClaimItem> Claims, IReadOnlyList<SubscriptionPeriodItem> Periods)> HistoryAsync(long tenantId, CancellationToken token)
    {
        var claims = await db.SubscriptionClaims.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.TenantId == tenantId)
            .OrderByDescending(c => c.RegisteredAt).ThenByDescending(c => c.Id)
            .ToListAsync(token);
        var periods = await db.SubscriptionPeriods.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.TenantId == tenantId)
            .OrderByDescending(p => p.StartsOn)
            .ToListAsync(token);
        var (route, name) = await BuildingAsync(tenantId, token);
        var periodOf = periods.ToDictionary(p => p.ClaimId, p => p.Id);
        var receipts = await ReceiptsAsync(claims, token);
        return (
            [.. claims.Select(c => Item(c, route, name, periodOf.TryGetValue(c.Id, out var id) ? id : null, receipts))],
            [.. periods.Select(p => new SubscriptionPeriodItem(p.Id, p.ClaimId, (Contracts.Billing.PeriodKind)(int)p.Kind, p.StartsOn, p.EndsOn, p.Fee.Rials, p.Amount.Rials, p.AcceptedAt))]);
    }

    private async Task<IReadOnlyList<SubscriptionClaimItem>> ItemsAsync(IReadOnlyList<SubscriptionClaim> claims, CancellationToken token)
    {
        var tenantIds = claims.Select(c => c.TenantId).Distinct().ToList();
        var claimIds = claims.Select(c => c.Id).ToList();
        var buildings = await (from t in db.Tenants.AsNoTracking()
                               join b in db.Buildings.IgnoreQueryFilters().AsNoTracking() on t.Id equals b.TenantId into named
                               from b in named.DefaultIfEmpty()
                               where tenantIds.Contains(t.Id)
                               select new { t.Id, t.Route, Name = b == null ? "" : b.Name }).ToDictionaryAsync(t => t.Id, token);
        var periods = await db.SubscriptionPeriods.IgnoreQueryFilters().AsNoTracking()
            .Where(p => claimIds.Contains(p.ClaimId))
            .ToDictionaryAsync(p => p.ClaimId, p => p.Id, token);
        var receipts = await ReceiptsAsync(claims, token);
        return [.. claims.Select(c => Item(
            c,
            buildings.TryGetValue(c.TenantId, out var b) ? b.Route : null,
            b?.Name ?? "",
            periods.TryGetValue(c.Id, out var id) ? id : null,
            receipts))];
    }

    private Task<IReadOnlyDictionary<long, FileItem>> ReceiptsAsync(IReadOnlyList<SubscriptionClaim> claims, CancellationToken token) =>
        files.ItemsAsync(claims.Select(c => c.ReceiptFileId), token);

    private async Task<(string? Route, string Name)> BuildingAsync(long tenantId, CancellationToken token)
    {
        var route = await db.Tenants.AsNoTracking().Where(t => t.Id == tenantId).Select(t => t.Route).SingleOrDefaultAsync(token);
        var name = await db.Buildings.IgnoreQueryFilters().AsNoTracking().Where(b => b.TenantId == tenantId).Select(b => b.Name).SingleOrDefaultAsync(token);
        return (route, name ?? "");
    }

    /// <summary>Each kind's price in effect on <paramref name="day"/>.</summary>
    private async Task<IReadOnlyDictionary<PeriodKind, SubscriptionPrice>> PricesOnAsync(DateOnly day, CancellationToken token) =>
        (await db.SubscriptionPrices.AsNoTracking().Where(p => p.EffectiveFrom <= day).ToListAsync(token))
            .GroupBy(p => p.Kind)
            .ToDictionary(g => g.Key, g => g.MaxBy(p => p.EffectiveFrom)!);

    private async Task<BillingSettingsResponse> DescribeAsync(BillingSettings settings, CancellationToken token)
    {
        var today = billing.Today;
        var current = await PricesOnAsync(today, token);
        var upcoming = await db.SubscriptionPrices.AsNoTracking().Where(p => p.EffectiveFrom > today).OrderBy(p => p.EffectiveFrom).ThenBy(p => p.Kind).ToListAsync(token);
        return new BillingSettingsResponse(
            settings.SubscriptionRequired,
            settings.TrialDays,
            settings.GraceDays,
            settings.FreeBelowApartments,
            (Contracts.Billing.MonthBasis)(int)settings.MonthBasis,
            [.. current.Values.OrderBy(p => p.Kind).Select(PriceItem)],
            [.. upcoming.Select(PriceItem)],
            Deposit(settings));
    }

    private static DepositAccountItem? Deposit(BillingSettings settings) =>
        settings is { DepositIban: { } iban, DepositAccountHolder: { } holder } ? new DepositAccountItem(iban, holder) : null;

    private static SubscriptionPriceItem PriceItem(SubscriptionPrice price) =>
        new((Contracts.Billing.PeriodKind)(int)price.Kind, price.PricePerApartmentMonth.Rials, price.Offered, price.EffectiveFrom);

    private static string Rials(Money money) => money.Rials.ToString("#,0", CultureInfo.InvariantCulture);

    /// <summary>Email goes out only once the change is committed.</summary>
    private async Task<Result<T>> AfterAsync<T>(Result<T> result, CancellationToken cancellationToken)
    {
        if (result.IsSuccess)
        {
            await notices.SendEmailsAsync(cancellationToken);
        }
        else
        {
            notices.Reset();
        }

        return result;
    }
}
