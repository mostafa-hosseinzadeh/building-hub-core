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
    /// field errors on <paramref name="field"/>. <paramref name="throughBot"/> marks a password set with a link from the bot:
    /// the next sign-in with it needs the authenticator app (R-0003 FR-11).</summary>
    Task<Result<bool>> SetPasswordAsync(long userId, string? password, string field, CancellationToken cancellationToken, bool throughBot = false);

    /// <summary>Checks a current TOTP code of an account with TOTP, counting a wrong code as a failed sign-in, so the
    /// account locks out after as many wrong codes as wrong passwords (R-0021 FR-5; step T.3c).</summary>
    Task<TotpCheck> CheckTotpAsync(long userId, string? code, CancellationToken cancellationToken);

    /// <summary>Counts a rejected approval, or a wrong number, as a failed sign-in (R-0021 FR-16, R-0003 AC-4). True when
    /// the account is locked out now.</summary>
    Task<bool> CountFailureAsync(long userId, CancellationToken cancellationToken);

    /// <summary>A merge of verified persons (ADR 0021 point 9): the merged account is locked for good, loses its
    /// password, TOTP and confirmed phone, and its sessions end; then the kept account takes the verified
    /// <paramref name="phone"/> (when there is one) and <paramref name="displayName"/>, and its sessions end too.</summary>
    Task<Result<bool>> MergeAsync(long mergedUserId, long keptUserId, string? phone, string displayName, CancellationToken cancellationToken);

    /// <summary>The account's own limit on buildings it may create; null follows the platform's (R-0023 FR-2).</summary>
    Task SetBuildingLimitAsync(long userId, int? maxBuildings, CancellationToken cancellationToken);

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
    DateTimeOffset? LastSignInAt,
    int? MaxBuildings = null,
    long? MergedIntoId = null);

public enum TotpCheck
{
    Valid,
    Invalid,

    /// <summary>Too many wrong codes or passwords: the account is locked out for a while, or merged for good.</summary>
    LockedOut,

    /// <summary>The account has no TOTP to check.</summary>
    NotEnabled,
}
