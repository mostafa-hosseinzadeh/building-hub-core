using BuildingHub.Contracts.Access;
using BuildingHub.Contracts.Building;
using BuildingHub.Domain.Common;

namespace BuildingHub.Application.Access;

/// <summary>User accounts, kept by ASP.NET Core Identity in Infrastructure. Methods that change an account save
/// through the same unit of work as <see cref="Common.IAppDb"/>, so they join its transaction.</summary>
public interface IUserAccounts
{
    /// <summary>Creates an account with a password. Errors name the fields of <see cref="NewAccount"/> in camelCase.</summary>
    Task<Result<long>> CreateAsync(NewAccount account, CancellationToken cancellationToken);

    /// <summary>Creates an account without a password (R-0003 FR-10). Errors name the fields of
    /// <see cref="CreateUserRequest"/> in camelCase.</summary>
    Task<Result<long>> CreateWithoutPasswordAsync(CreateUserRequest account, CancellationToken cancellationToken);

    /// <summary>The account, or null when there is none.</summary>
    Task<AccountInfo?> FindAsync(long userId, CancellationToken cancellationToken);

    /// <summary>The accounts of <paramref name="userIds"/> that exist, by id.</summary>
    Task<IReadOnlyDictionary<long, AccountInfo>> FindManyAsync(IReadOnlyCollection<long> userIds, CancellationToken cancellationToken);

    /// <summary>The account whose phone number or user name is <paramref name="login"/>, or null.</summary>
    Task<AccountInfo?> FindByLoginAsync(string? login, CancellationToken cancellationToken);

    /// <summary>Accounts whose name, user name or phone number contains <paramref name="search"/>, by display name.</summary>
    Task<(IReadOnlyList<AccountInfo> Items, int Total)> ListAsync(string? search, int skip, int take, CancellationToken cancellationToken);

    /// <summary>Changes the phone number, the main identity. The only error is a field error on <c>phone</c>.</summary>
    Task<Result<string>> ChangePhoneAsync(long userId, string? phone, CancellationToken cancellationToken);

    /// <summary>Sets a new password without the old one, unlocks the account and ends its other sessions. Errors are
    /// field errors on <paramref name="field"/>.</summary>
    Task<Result<bool>> SetPasswordAsync(long userId, string? password, string field, CancellationToken cancellationToken);

    /// <summary>Makes open sessions of the account re-read its roles, or end, at their next check (within a minute).</summary>
    Task InvalidateSessionsAsync(long userId, CancellationToken cancellationToken);
}

/// <summary>What use cases need to know about an account.</summary>
public sealed record AccountInfo(
    long Id,
    string DisplayName,
    string? UserName,
    string Phone,
    string? Email,
    bool HasPassword,
    bool TotpEnabled,
    bool IsLockedOut,
    DateTimeOffset? LastSignInAt);
