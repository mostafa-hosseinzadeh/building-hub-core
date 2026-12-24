using System.Security.Cryptography;
using System.Text;
using BuildingHub.Application.Ledger;
using Microsoft.Extensions.Configuration;

namespace BuildingHub.Infrastructure.Security;

/// <summary>
/// The keys of <c>Ledger:Seal:Keys</c> (R-0030 FR-4, docs/security/README.md), separated by commas: the first signs new
/// entries, the others only verify what they signed. A key's ID is derived from the key, so an ID cannot be mistyped or
/// given to another key.
/// </summary>
public sealed class LedgerSealKeys : ILedgerSealKeys
{
    public const string Setting = "Ledger:Seal:Keys";
    public const int KeyMinLength = 32;

    private readonly Dictionary<string, byte[]> _keys = new(StringComparer.Ordinal);

    /// <summary>Reads the setting; a missing or short key stops the application at start-up, in every environment (CONF
    /// rules): an entry posted without a copy can never be proven later (FR-2).</summary>
    public LedgerSealKeys(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var keys = (configuration[Setting] ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (keys.Length == 0)
        {
            throw new InvalidOperationException($"{Setting} is required (environment variable Ledger__Seal__Keys): the key that signs posted entries, for example from \"openssl rand -base64 32\".");
        }

        if (keys.Any(k => k.Length < KeyMinLength))
        {
            throw new InvalidOperationException($"Each key of {Setting} (environment variable Ledger__Seal__Keys) needs at least {KeyMinLength} characters.");
        }

        foreach (var key in keys.Select(Encoding.UTF8.GetBytes))
        {
            var id = Convert.ToHexStringLower(HMACSHA256.HashData(key, "BuildingHub.Ledger.Seal key id"u8))[..Domain.Ledger.EntrySeal.KeyIdMaxLength];
            CurrentKeyId ??= id;
            _keys[id] = key;
        }
    }

    /// <inheritdoc/>
    public string CurrentKeyId { get; } = null!;

    /// <inheritdoc/>
    public string Sign(string text) => Convert.ToHexStringLower(Hash(_keys[CurrentKeyId], text));

    /// <inheritdoc/>
    public bool? Verify(string keyId, string text, string signature)
    {
        ArgumentNullException.ThrowIfNull(signature);
        return _keys.TryGetValue(keyId, out var key)
            ? CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(Convert.ToHexStringLower(Hash(key, text))), Encoding.UTF8.GetBytes(signature))
            : null;
    }

    private static byte[] Hash(byte[] key, string text) => HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(text));
}
