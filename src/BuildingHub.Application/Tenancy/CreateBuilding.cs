using BuildingHub.Application.Audit;
using BuildingHub.Application.Buildings;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Building;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Ledger;
using BuildingHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Building = BuildingHub.Domain.Buildings.Building;

namespace BuildingHub.Application.Tenancy;

/// <summary>
/// Creates a building (R-0023 FR-2): its tenant, its settings, its route when one is given, and the first management
/// term and active membership of its manager, in one transaction. <see cref="NewBuildings"/> offers it to users who
/// verified their mobile in the platform bot, who become the manager (step T.3c). The building starts with the fixed
/// chart of accounts, the four funds, the initial period from its go-live date on (R-0007 FR-1, FR-2, R-0032 FR-2), a cash box and the
/// first cost categories (R-0012 FR-1).
/// </summary>
public sealed class CreateBuilding(IAppDb db, AuditLog audit, TenantScope tenant, TimeProvider clock)
{
    public async Task<Result<long>> ExecuteAsync(long managerUserId, BuildingSetup input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var errors = new List<DomainError>(NewBuilding(input).Errors);
        if (input.Route is not null)
        {
            errors.AddRange(Tenant.NormalizeRoute(input.Route, "route").Errors);
        }

        if (errors.Count > 0)
        {
            return Result.Failure<long>(errors);
        }

        try
        {
            return await db.InTransactionAsync(token => CreateAsync(managerUserId, input, token), cancellationToken);
        }
        catch (DbUpdateException e) when (BuildingRoutes.IsRouteTaken(db, e))
        {
            return new DomainError(TenantErrors.RouteTaken, "route");
        }
    }

    private async Task<Result<long>> CreateAsync(long managerUserId, BuildingSetup input, CancellationToken token)
    {
        var created = Tenant.Create();
        if (input.Route is not null)
        {
            created.SetFirstRoute(input.Route);
            if (await BuildingRoutes.IsTakenAsync(db, created.Route!, null, token))
            {
                return new DomainError(TenantErrors.RouteTaken, "route");
            }
        }

        db.Tenants.Add(created);
        await db.SaveAsync(token);
        tenant.Enter(created.Id, created.Route);
        if (created.Route is not null)
        {
            db.TenantRoutes.Add(TenantRoute.Record(created.Id, created.Route));
        }

        var building = NewBuilding(input).Value;
        db.Buildings.Add(building);
        db.Blocks.Add(Domain.Buildings.Block.CreateFirst());
        db.ManagementTerms.Add(ManagementTerm.StartFirst(managerUserId, clock.GetUtcNow()));
        db.Memberships.Add(Membership.Start(managerUserId, MembershipStatus.Active));

        var accounts = ChartOfAccounts.CreateAccounts();
        db.Accounts.AddRange(accounts);
        db.MoneyAccounts.Add(Domain.Treasury.MoneyAccount.CashBox(building.GoLiveDate));
        db.Funds.AddRange(ChartOfAccounts.CreateFunds());
        db.FiscalYears.Add(FiscalYear.OpenFirst(building.GoLiveDate, building.FiscalYearStartMonth, building.FiscalYearStartDay));

        // The trial starts now, or, below the free limit, when the building reaches it (R-0026 FR-1b, FR-3).
        var subscription = Domain.Billing.Subscription.Create();
        var billing = await db.BillingSettings.AsNoTracking().SingleAsync(token);
        if (billing.FreeBelowApartments is null)
        {
            subscription.StartTrial(Access.UserRoles.PlatformDate(clock.GetUtcNow()), billing.TrialDays);
        }

        db.Subscriptions.Add(subscription);
        await db.SaveAsync(token);
        db.CostCategories.AddRange(Domain.Charges.StartingCategories.Create(accounts.ToDictionary(a => a.Code, a => a.Id)));

        audit.Record("tenancy.building_created", nameof(Building), building.Id, new
        {
            created.Route,
            building.Name,
            building.TimeZone,
            building.GoLiveDate,
            ManagerUserId = managerUserId,
        });
        await db.SaveAsync(token);
        return created.Id;
    }

    private static Result<Building> NewBuilding(BuildingSetup input) => Building.Create(
        input.Name,
        input.Address,
        input.TimeZone,
        input.GoLiveDate,
        BuildingSettings.ToDomain(input.DefaultCurrencyUnit),
        BuildingSettings.ToDomain(input.DefaultDigits));
}
