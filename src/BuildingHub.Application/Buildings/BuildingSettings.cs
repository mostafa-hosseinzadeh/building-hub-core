using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Application.Ledger;
using BuildingHub.Contracts.Building;
using BuildingHub.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Building = BuildingHub.Domain.Buildings.Building;

namespace BuildingHub.Application.Buildings;

/// <summary>Reads and changes the building settings (R-0001 FR-1). The endpoints allow changes to the administrator only.</summary>
public sealed class BuildingSettings(IAppDb db, FiscalYears years, ILedgerLocks locks, AuditLog audit)
{
    public static readonly DomainError NotSetUp = new(Contracts.Errors.ErrorCodes.BuildingNotSetUp);

    public async Task<Result<BuildingResponse>> GetAsync(CancellationToken cancellationToken) =>
        await db.Buildings.AsNoTracking().SingleOrDefaultAsync(cancellationToken) is { } building
            ? ToResponse(building, await ShownBlocks.ListAsync(db, cancellationToken))
            : NotSetUp;

    public Task<Result<BuildingResponse>> UpdateAsync(UpdateBuildingSettingsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return db.InTransactionAsync(
            async token =>
            {
                // The books may start at the same moment, which fixes the start day (R-0032).
                await locks.LockFiscalYearsAsync(token);
                var building = await db.Buildings.SingleOrDefaultAsync(token);
                if (building is null)
                {
                    return NotSetUp;
                }

                var before = Audited(building);
                List<DomainError> errors = [.. building.ChangeSettings(
                    request.Name,
                    request.Address,
                    request.TimeZone,
                    request.GoLiveDate,
                    ToDomain(request.DefaultCurrencyUnit),
                    ToDomain(request.DefaultDigits))];
                if (request.ChargeDueDays is { } dueDays)
                {
                    errors.AddRange(building.SetChargeDueDays(dueDays));
                }

                if (errors.Count > 0)
                {
                    return Result.Failure<BuildingResponse>(errors);
                }

                await years.MoveFirstAsync(building, token);
                building.SetMissingAttachmentWarning(request.WarnMissingAttachments ?? building.WarnMissingAttachments);

                audit.Record("building.settings_changed", nameof(Building), building.Id, new { Before = before, After = Audited(building) });
                await db.SaveAsync(token);
                return ToResponse(building, await ShownBlocks.ListAsync(db, token));
            },
            cancellationToken);
    }

    internal static Domain.Buildings.CurrencyUnit ToDomain(Contracts.Building.CurrencyUnit unit) => unit switch
    {
        Contracts.Building.CurrencyUnit.Irr => Domain.Buildings.CurrencyUnit.Irr,
        Contracts.Building.CurrencyUnit.Irt => Domain.Buildings.CurrencyUnit.Irt,
        _ => (Domain.Buildings.CurrencyUnit)(-1),
    };

    internal static Domain.Buildings.DigitStyle ToDomain(Contracts.Building.DigitStyle digits) => digits switch
    {
        Contracts.Building.DigitStyle.Western => Domain.Buildings.DigitStyle.Western,
        Contracts.Building.DigitStyle.Persian => Domain.Buildings.DigitStyle.Persian,
        _ => (Domain.Buildings.DigitStyle)(-1),
    };

    private static object Audited(Building b) =>
        new { b.Name, b.Address, b.TimeZone, b.GoLiveDate, DefaultCurrencyUnit = b.DefaultCurrencyUnit.ToString(), DefaultDigits = b.DefaultDigits.ToString(), b.WarnMissingAttachments, b.ChargeDueDays };

    private static BuildingResponse ToResponse(Building b, IReadOnlyList<BlockReference> blocks) => new(
        b.Name,
        b.Address,
        b.TimeZone,
        b.FiscalYearStartMonth,
        b.FiscalYearStartDay,
        b.GoLiveDate,
        b.DefaultCurrencyUnit == Domain.Buildings.CurrencyUnit.Irt ? Contracts.Building.CurrencyUnit.Irt : Contracts.Building.CurrencyUnit.Irr,
        b.DefaultDigits == Domain.Buildings.DigitStyle.Persian ? Contracts.Building.DigitStyle.Persian : Contracts.Building.DigitStyle.Western,
        b.IsLive,
        blocks,
        b.WarnMissingAttachments,
        b.ChargeDueDays);
}
