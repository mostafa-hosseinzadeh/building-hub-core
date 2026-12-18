using BuildingHub.Contracts.Building;
using BuildingHub.Domain.Common;

namespace BuildingHub.Application.Access;

/// <summary>User accounts, kept by ASP.NET Core Identity in Infrastructure. Methods that change an account save
/// through the same unit of work as <see cref="Common.IAppDb"/>, so they join its transaction.</summary>
public interface IUserAccounts
{
    /// <summary>Creates an account with a password. Errors name the fields of <see cref="NewAccount"/> in camelCase.</summary>
    Task<Result<long>> CreateAsync(NewAccount account, CancellationToken cancellationToken);

    /// <summary>Creates an account without a password for a person who just verified <paramref name="phone"/>
    /// (R-0003 FR-10; ADR 0021 point 2). Errors are field errors on <c>phone</c> and <c>displayName</c>.</summary>
    Task<Result<long>> CreateVerifiedAsync(string displayName, string phone, CancellationToken cancellationToken);

    /// <summary>The account, or null when there is none.</summary>
    Task<AccountInfo?> FindAsync(long userId, CancellationToken cancellationToken);

    /// <summary>The accounts of <paramref name="userIds"/> that exist, by id.</summary>
    Task<IReadOnlyDictionary<long, AccountInfo>> FindManyAsync(IReadOnlyCollection<long> userIds, CancellationToken cancellationToken);

    /// <summary>The account whose phone number or user name is <paramref name="login"/>, or null.</summary>
    Task<AccountInfo?> FindByLoginAsync(string? login, CancellationToken cancellationToken);

    /// <summary>Accounts whose name, user name or phone number contains <paramref name="search"/>, by display name.</summary>
    Task<(IReadOnlyList<AccountInfo> Items, int Total)> ListAsync(string? search, int skip, int take, CancellationToken cancellationToken);

    /// <summary>Gives the account the verified <paramref name="phone"/> and the verified person's name, and ends its
    /// sessions (ADR 0021 points 2 and 11). Errors are field errors on <c>phone</c> and <c>displayName</c>.</summary>
    Task<Result<bool>> MarkVerifiedAsync(long userId, string phone, string displayName, CancellationToken cancellationToken);

    /// <summary>The account's mobile moved to another messenger account (ADR 0021 point 7): the phone stays on the
    /// account but is no longer confirmed, so another account may verify it, and the account's sessions end.</summary>
    Task ReleasePhoneAsync(long userId, CancellationToken cancellationToken);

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
    bool PhoneVerified,
    bool HasPassword,
    bool TotpEnabled,
    bool IsLockedOut,
    DateTimeOffset? LastSignInAt);
