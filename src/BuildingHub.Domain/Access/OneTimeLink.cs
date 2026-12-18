using System.Security.Cryptography;
using System.Text;
using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.Access;

public enum OneTimeLinkPurpose
{
    /// <summary>Signs the verified person in to the site, from the bot (R-0021 FR-15; ADR 0021 point 2).</summary>
    SignIn,

    /// <summary>Lets the verified person set a new password, from the bot (ADR 0021 point 8).</summary>
    PasswordReset,

    /// <summary>Opens the bot from the site for the signed-in account, so the contact shared there verifies that
    /// account (an unverified account: the first administrator, or one whose number moved).</summary>
    Connect,

    /// <summary>Opens the bot from the site for the signed-in old account, so the person confirms in the chat verified
    /// as their new person that the two are one (ADR 0021 point 9; step T.3c).</summary>
    Merge,
}

/// <summary>
/// A one-time link token (<c>Access.OneTimeLink</c>): 256 random bits, valid 15 minutes, used once. Only its SHA-256
/// hash is stored. Sign-in and reset links travel in the URL fragment, which browsers do not send to the server, and
/// are never kept in the outbox; connect links travel in the bot's <c>start</c> parameter. Issuing a link revokes the
/// account's earlier open links of the same purpose, and a number move revokes all of them (ADR 0021 point 7).
/// </summary>
public sealed class OneTimeLink : TrackedEntity
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);

    /// <summary>The length of the token text: 32 bytes in base64url without padding.</summary>
    public const int TokenLength = 43;

    private OneTimeLink()
    {
        TokenHash = "";
    }

    public long UserId { get; private set; }

    public OneTimeLinkPurpose Purpose { get; private set; }

    public string TokenHash { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? UsedAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public bool IsOpen => UsedAt is null && RevokedAt is null;

    public static (OneTimeLink Link, string Token) Issue(long userId, OneTimeLinkPurpose purpose, DateTimeOffset now)
    {
        var token = Base64Url(RandomNumberGenerator.GetBytes(32));
        return (new OneTimeLink { UserId = userId, Purpose = purpose, TokenHash = Hash(token), ExpiresAt = now + Lifetime }, token);
    }

    /// <summary>The stored hash of <paramref name="token"/>, or null when it cannot be a token; links are found by it.</summary>
    public static string? HashOf(string? token) =>
        token is { Length: TokenLength } && token.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ? Hash(token) : null;

    public bool CanBeUsed(DateTimeOffset now) => IsOpen && now < ExpiresAt;

    public void Use(DateTimeOffset now) => UsedAt = now;

    public void Revoke(DateTimeOffset now) => RevokedAt ??= now;

    private static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(token)));

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

public static class OneTimeLinkErrors
{
    /// <summary>The link is unknown, used, revoked or expired; the person asks the bot for a new one.</summary>
    public const string Invalid = "access.link_invalid";
}
