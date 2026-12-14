using BuildingHub.Application.Access;
using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Application.Tenancy;
using BuildingHub.Contracts.Building;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Buildings;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Building = BuildingHub.Domain.Buildings.Building;

namespace BuildingHub.Application.Buildings;

/// <summary>
/// The setup wizard (R-0001 FR-4): creates the first building (its tenant with the route, and its settings), the
/// administrator and the building's first management term in one transaction. Refused once any building exists;
/// step T.2 replaces it with the installation wizard and buildings created by the administrator (R-0023). The fixed chart of accounts and the funds join this step in milestone 2 (plan step M2).
/// The caller checks the one-time setup code before calling.
/// </summary>
public sealed class SetupBuilding(IAppDb db, IUserAccounts accounts, AuditLog audit, TenantScope tenant, TimeProvider clock)
{
    /// <summary>The unique index on building routes: two setups racing with the same route meet here.</summary>
    public const string RouteIndex = "IX_Tenant_Route";

    public async Task<Result<SetupResponse>> ExecuteAsync(SetupRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var checkedInput = Validate(request);
        if (checkedInput is not null)
        {
            return Result.Failure<SetupResponse>(checkedInput);
        }

        try
        {
            return await db.InTransactionAsync(token => CreateAsync(request, token), cancellationToken);
        }
        catch (DbUpdateException e) when (db.IsUniqueViolation(e, RouteIndex))
        {
            return new DomainError(BuildingErrors.AlreadyExists);
        }
    }

    private static List<DomainError>? Validate(SetupRequest request)
    {
        var errors = new List<DomainError>();
        if (request.Building is null)
        {
            errors.Add(new DomainError(TextRules.Required, "building"));
        }
        else
        {
            var building = CreateBuilding(request.Building);
            errors.AddRange(building.Errors.Select(e => e.Under("building")));
            errors.AddRange(Tenant.Create(request.Building.Route).Errors.Select(e => e.Under("building")));
        }

        if (request.Administrator is null)
        {
            errors.Add(new DomainError(TextRules.Required, "administrator"));
        }

        if (!request.AdministratorIsManager && request.Manager is null)
        {
            errors.Add(new DomainError(TextRules.Required, "manager"));
        }

        return errors.Count == 0 ? null : errors;
    }

    private async Task<Result<SetupResponse>> CreateAsync(SetupRequest request, CancellationToken token)
    {
        if (await db.Tenants.AnyAsync(token))
        {
            return new DomainError(BuildingErrors.AlreadyExists);
        }

        var created = Tenant.Create(request.Building.Route).Value;
        db.Tenants.Add(created);
        await db.SaveAsync(token);
        tenant.Enter(created.Id, created.Route);

        var building = CreateBuilding(request.Building).Value;
        db.Buildings.Add(building);

        var administrator = await accounts.CreateAsync(request.Administrator, token);
        if (!administrator.IsSuccess)
        {
            return Result.Failure<SetupResponse>([.. administrator.Errors.Select(e => e.Under("administrator"))]);
        }

        var managerId = administrator.Value;
        if (!request.AdministratorIsManager)
        {
            var manager = await accounts.CreateAsync(request.Manager!, token);
            if (!manager.IsSuccess)
            {
                return Result.Failure<SetupResponse>([.. manager.Errors.Select(e => e.Under("manager"))]);
            }

            managerId = manager.Value;
        }

        var now = clock.GetUtcNow();
        db.RoleAssignments.Add(RoleAssignment.Create(administrator.Value, Role.Administrator, building.DateOf(now)).Value);
        db.ManagementTerms.Add(ManagementTerm.StartFirst(managerId, now));
        await db.SaveAsync(token);

        audit.Record("building.setup", nameof(Building), building.Id, new
        {
            created.Route,
            building.Name,
            building.TimeZone,
            building.GoLiveDate,
            AdministratorUserId = administrator.Value,
            ManagerUserId = managerId,
        });
        await db.SaveAsync(token);

        return new SetupResponse(building.Id, created.Route, administrator.Value, managerId);
    }

    private static Result<Building> CreateBuilding(BuildingSetup input) => Building.Create(
        input.Name,
        input.Address,
        input.TimeZone,
        input.GoLiveDate,
        BuildingSettings.ToDomain(input.DefaultCurrencyUnit),
        BuildingSettings.ToDomain(input.DefaultDigits));
}
