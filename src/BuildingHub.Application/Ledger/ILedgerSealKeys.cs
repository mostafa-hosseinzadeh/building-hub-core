namespace BuildingHub.Application.Ledger;

/// <summary>The keys that sign posted entries (R-0030 FR-1, FR-4). They come from configuration and are never in the
/// database.</summary>
public interface ILedgerSealKeys
{
    /// <summary>The key that signs new entries.</summary>
    string CurrentKeyId { get; }

    /// <summary>HMAC-SHA256 of <paramref name="text"/> with the current key, in lower-case hex.</summary>
    string Sign(string text);

    /// <summary>Whether <paramref name="signature"/> is that of <paramref name="text"/> with the key
    /// <paramref name="keyId"/>; null when that key is not configured.</summary>
    bool? Verify(string keyId, string text, string signature);
}
