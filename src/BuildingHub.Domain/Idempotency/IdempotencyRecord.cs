using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.Idempotency;

/// <summary>A finished financial POST (<c>System.IdempotencyRecord</c>, ADR 0010; REL-01 to REL-03): one user's key for
/// one operation in one building. It is inserted before the work and commits with it, so attempts with the same key
/// have one effect, and a repeat gets the stored response.</summary>
public sealed class IdempotencyRecord : ITenantOwned
{
    public const int OperationMaxLength = 60;

    private IdempotencyRecord()
    {
        Operation = "";
        Fingerprint = "";
        Response = "";
    }

    public long Id { get; private set; }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public long UserId { get; private set; }

    public string Operation { get; private set; }

    /// <summary>The key the client created before its first attempt.</summary>
    public Guid Key { get; private set; }

    /// <summary>SHA-256 of the input, in hexadecimal: the same key with another input is refused.</summary>
    public string Fingerprint { get; private set; }

    /// <summary>The response as JSON; empty only inside the transaction that does the work.</summary>
    public string Response { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static IdempotencyRecord Claim(long userId, string operation, Guid key, string fingerprint, DateTimeOffset now) =>
        new() { UserId = userId, Operation = operation, Key = key, Fingerprint = fingerprint, CreatedAt = now };

    public void Complete(string response) => Response = response;
}
