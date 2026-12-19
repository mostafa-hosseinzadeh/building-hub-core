using BuildingHub.Application.Access;
using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Errors;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Application.Tenancy;

/// <summary>Where the first administrator comes from (R-0023 FR-1).</summary>
public enum AdministratorSource
{
    /// <summary>The installation wizard on the site, open until the installation has an administrator.</summary>
    Wizard,

    /// <summary>The <c>--create-admin</c> command on the server, which works at any time.</summary>
    Command,
}

/// <summary>
/// The installation wizard and the <c>--create-admin</c> command (R-0023 FR-1): both create an administrator. The
/// wizard creates the first one only, so it is closed for good once the installation is marked installed or has an
/// administrator; the command also adds further administrators, for instance when the only one is locked out. The
/// installation mark is set with a conditional update, so of two wizards racing on a fresh installation only one wins.
/// </summary>
public sealed class Installation(IAppDb db, IUserAccounts accounts, AuditLog audit, TimeProvider clock)
{
    /// <summary>True when the wizard may run: it is enabled (<c>Setup:WizardEnabled</c>) and nobody installed yet.</summary>
    public async Task<bool> IsWizardOpenAsync(bool wizardEnabled, CancellationToken cancellationToken) =>
        wizardEnabled && !await IsInstalledAsync(cancellationToken);

    public async Task<bool> IsInstalledAsync(CancellationToken cancellationToken) =>
        await db.PlatformSettings.AsNoTracking().AnyAsync(s => s.InstalledAt != null, cancellationToken)
        || await db.RoleAssignments.AsNoTracking().AnyAsync(a => a.TenantId == null && a.Role == Role.Administrator, cancellationToken);

    /// <summary>Creates an administrator with a password and marks the installation installed. From the wizard it is
    /// refused as not found once installed (R-0023 AC-1). Account errors name the fields under
    /// <c>administrator</c>.</summary>
    public async Task<Result<long>> CreateAdministratorAsync(NewAccount account, AdministratorSource source, Domain.Billing.MonthBasis? monthBasis, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(account);
        if (source == AdministratorSource.Wizard && await IsInstalledAsync(cancellationToken))
        {
            return new DomainError(ErrorCodes.NotFound);
        }

        return await db.InTransactionAsync<long>(
            async token =>
            {
                var now = clock.GetUtcNow();
                var marked = await db.PlatformSettings.Where(s => s.InstalledAt == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.InstalledAt, now), token);
                if (marked == 0 && source == AdministratorSource.Wizard)
                {
                    return new DomainError(ErrorCodes.NotFound);
                }

                // The month basis of subscription periods is chosen once, with the installation (owner's decision at
                // the start of step T.5); Jalali unless chosen.
                var billing = await db.BillingSettings.SingleAsync(token);
                if (billing.MonthBasisSetAt is null)
                {
                    billing.ChooseMonthBasis(monthBasis ?? Domain.Billing.MonthBasis.Jalali, now);
                }
                else if (monthBasis is { } basis && basis != billing.MonthBasis)
                {
                    return new DomainError(Domain.Billing.BillingErrors.MonthBasisFixed);
                }

                var created = await accounts.CreateAsync(account, token);
                if (!created.IsSuccess)
                {
                    return Result.Failure<long>([.. created.Errors.Select(e => e.Under("administrator"))]);
                }

                db.RoleAssignments.Add(RoleAssignment.Create(created.Value, Role.Administrator, UserRoles.PlatformDate(now)).Value);
                audit.Record("platform.administrator_created", "UserAccount", created.Value, new { Source = source.ToString(), MonthBasis = billing.MonthBasis.ToString() }, created.Value);
                await db.SaveAsync(token);
                return created.Value;
            },
            cancellationToken);
    }
}
