using BuildingHub.Contracts.Building;
using BuildingHub.Domain.Common;

namespace BuildingHub.Application.Access;

/// <summary>User accounts, kept by ASP.NET Core Identity in Infrastructure.</summary>
public interface IUserAccounts
{
    /// <summary>Creates an account. Errors name the fields of <see cref="NewAccount"/> in camelCase.</summary>
    Task<Result<long>> CreateAsync(NewAccount account, CancellationToken cancellationToken);
}
