using BuildingHub.Application.Access;
using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Building;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Buildings;
using BuildingHub.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Building = BuildingHub.Domain.Buildings.Building;

namespace BuildingHub.Application.Buildings;

/// <summary>
/// The setup wizard (R-0001 FR-4): creates the building, the first administrator and the first management term in one
/// transaction. The fixed chart of accounts and the funds join this step in milestone 2 (plan step M2).
/// The caller checks the one-time setup code before calling.
/// </summary>
public sealed class SetupBuilding(IAppDb db, IUserAccounts accounts, AuditLog audit, TimeProvider clock)
{
    /// <summary>The unique index that allows a single building row.</summary>
    public const string SingleBuildingIndex = "IX_Building_Single";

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
        catch (DbUpdateException e) when (db.IsUniqueViolation(e, SingleBuildingIndex))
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
        if (await db.Buildings.AnyAsync(token))
        {
            return new DomainError(BuildingErrors.AlreadyExists);
        }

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
            building.Name,
            building.TimeZone,
            building.GoLiveDate,
            AdministratorUserId = administrator.Value,
            ManagerUserId = managerId,
        });
        await db.SaveAsync(token);

        return new SetupResponse(building.Id, administrator.Value, managerId);
    }

    private static Result<Building> CreateBuilding(BuildingSetup input) => Building.Create(
        input.Name,
        input.Address,
        input.TimeZone,
        input.GoLiveDate,
        input.DefaultCurrencyUnit switch
        {
            Contracts.Building.CurrencyUnit.Irr => Domain.Buildings.CurrencyUnit.Irr,
            Contracts.Building.CurrencyUnit.Irt => Domain.Buildings.CurrencyUnit.Irt,
            _ => (Domain.Buildings.CurrencyUnit)(-1),
        },
        input.DefaultDigits switch
        {
            Contracts.Building.DigitStyle.Western => Domain.Buildings.DigitStyle.Western,
            Contracts.Building.DigitStyle.Persian => Domain.Buildings.DigitStyle.Persian,
            _ => (Domain.Buildings.DigitStyle)(-1),
        });
}
