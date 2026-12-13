using System.Security.Cryptography;
using System.Text;
using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.Access;

public enum AccessCodePurpose
{
    /// <summary>Lets a person set the first password of an account (R-0003 FR-2, FR-10).</summary>
    Invitation,

    /// <summary>Lets a user who forgot the password set a new one (R-0003 FR-5).</summary>
    PasswordReset,
}

/// <summary>
/// A one-time code a manager or administrator issues and gives to the person out of band. It is shown once; only its
/// SHA-256 hash is stored, which is enough because the code is 60 random bits, not something a person chose. Issuing a
/// new code revokes the account's earlier unused ones. <see cref="TrackedEntity.CreatedAt"/> and
/// <see cref="TrackedEntity.CreatedBy"/> say when and by whom it was issued.
/// </summary>
public sealed class AccessCode : TrackedEntity
{
    /// <summary>An invitation lasts a week, so the person has time to act on it.</summary>
    public static readonly TimeSpan InvitationLifetime = TimeSpan.FromDays(7);

    /// <summary>A reset code lasts 24 hours (R-0003 AC-3).</summary>
    public static readonly TimeSpan ResetLifetime = TimeSpan.FromHours(24);

    /// <summary>Crockford's base 32: no I, L, O or U, so the code survives being read aloud or copied by hand.</summary>
    private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
    private const int Length = 12;

    private AccessCode()
    {
        CodeHash = "";
    }

    public long UserId { get; private set; }

    public AccessCodePurpose Purpose { get; private set; }

    /// <summary>Lower-case hex SHA-256 of the normalised code.</summary>
    public string CodeHash { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? UsedAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    /// <summary>Creates a code for <paramref name="userId"/>; returns the entity and the text to show once, in groups
    /// of four (<c>ABCD-EFGH-JKMN</c>).</summary>
    public static (AccessCode Code, string Text) Issue(long userId, AccessCodePurpose purpose, DateTimeOffset now)
    {
        var raw = new string([.. RandomNumberGenerator.GetItems<char>(Alphabet, Length)]);
        var code = new AccessCode
        {
            UserId = userId,
            Purpose = purpose,
            CodeHash = Hash(raw),
            ExpiresAt = now + (purpose == AccessCodePurpose.Invitation ? InvitationLifetime : ResetLifetime),
        };
        return (code, string.Join('-', raw.Chunk(4).Select(group => new string(group))));
    }

    public bool IsOpen => UsedAt is null && RevokedAt is null;

    public bool IsExpired(DateTimeOffset now) => now >= ExpiresAt;

    /// <summary>Compares in constant time. Case, spaces, hyphens, Persian digits and the letters Crockford maps to
    /// digits (I, L to 1; O to 0) do not matter.</summary>
    public bool Matches(string? text)
    {
        var normalized = Normalize(text);
        return normalized.Length == Length
            && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Hash(normalized)), Encoding.ASCII.GetBytes(CodeHash));
    }

    public void Use(DateTimeOffset now) => UsedAt = now;

    public void Revoke(DateTimeOffset now) => RevokedAt = now;

    internal static string Normalize(string? text)
    {
        var builder = new StringBuilder();
        foreach (var c in Calendar.Digits.ToWestern(text ?? "").ToUpperInvariant())
        {
            switch (c)
            {
                case ' ' or '-':
                    continue;
                case 'I' or 'L':
                    builder.Append('1');
                    break;
                case 'O':
                    builder.Append('0');
                    break;
                default:
                    builder.Append(c);
                    break;
            }
        }

        return builder.ToString();
    }

    private static string Hash(string normalized) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(normalized)));
}
