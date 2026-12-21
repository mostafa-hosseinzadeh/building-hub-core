using System.Security.Cryptography;
using System.Text.Json;
using BuildingHub.Contracts.Errors;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Idempotency;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Application.Common;

/// <summary>
/// Runs a financial POST once per <c>Idempotency-Key</c> (ADR 0010; REL-01 to REL-03). The key is claimed by inserting
/// its record at the start of the transaction that does the work, so the unique index makes a concurrent attempt wait
/// and then read the stored response, and the response commits together with the money. A refused request changes
/// nothing and leaves no record: a repeat is checked again. Records are kept for <see cref="KeptFor"/>.
/// </summary>
public sealed class Idempotency(IAppDb db, IRequestContext request, TimeProvider clock)
{
    public const string KeyIndex = "IX_IdempotencyRecord_Key";

    public static readonly TimeSpan KeptFor = TimeSpan.FromHours(24);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Runs <paramref name="work"/> in one transaction, or returns the response stored for
    /// <paramref name="key"/>. <paramref name="input"/> is everything that says what is asked, without codes that change
    /// between attempts. <paramref name="guard"/> runs before the transaction and only when the work will run: a
    /// repeat needs no second TOTP code.</summary>
    public async Task<Result<T>> RunAsync<T>(
        string operation,
        Guid key,
        object input,
        Func<CancellationToken, Task<Result<T>>> work,
        CancellationToken cancellationToken,
        Func<CancellationToken, Task<DomainError?>>? guard = null)
    {
        ArgumentNullException.ThrowIfNull(work);
        var userId = request.UserId!.Value;
        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input, Json)));
        if (await FindAsync<T>(userId, operation, key, fingerprint, cancellationToken) is { } stored)
        {
            return stored;
        }

        if (guard is not null && await guard(cancellationToken) is { } refused)
        {
            return refused;
        }

        try
        {
            return await db.InTransactionAsync(
                async token =>
                {
                    var record = IdempotencyRecord.Claim(userId, operation, key, fingerprint, clock.GetUtcNow());
                    db.IdempotencyRecords.Add(record);
                    await db.SaveAsync(token);
                    var result = await work(token);
                    if (result.IsSuccess)
                    {
                        record.Complete(JsonSerializer.Serialize(result.Value, Json));
                        await db.SaveAsync(token);
                    }

                    return result;
                },
                cancellationToken);
        }
        catch (DbUpdateException e) when (db.IsUniqueViolation(e, KeyIndex))
        {
            // Another attempt with the key finished first.
            return await FindAsync<T>(userId, operation, key, fingerprint, cancellationToken) ?? new DomainError(ErrorCodes.Conflict);
        }
    }

    private async Task<Result<T>?> FindAsync<T>(long userId, string operation, Guid key, string fingerprint, CancellationToken cancellationToken)
    {
        var record = await db.IdempotencyRecords.AsNoTracking()
            .SingleOrDefaultAsync(r => r.UserId == userId && r.Operation == operation && r.Key == key, cancellationToken);
        if (record is null)
        {
            return null;
        }

        return record.Fingerprint == fingerprint
            ? JsonSerializer.Deserialize<T>(record.Response, Json)!
            : new DomainError(ErrorCodes.IdempotencyKeyReused);
    }
}
