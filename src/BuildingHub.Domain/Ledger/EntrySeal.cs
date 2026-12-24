using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.Ledger;

/// <summary>The signed copy of a posted entry (<c>Ledger.EntrySeal</c>, R-0030, ADR 0025). The signature covers the copy
/// and the signature of the entry before it in the fiscal year, so an entry that was changed, removed, inserted or moved
/// around the application is found. It never changes and is never deleted, like the entry.</summary>
public sealed class EntrySeal : ITenantOwned
{
    /// <summary>The format of new copies. A later column of the entry or its lines makes a new number; older copies keep
    /// theirs, and are compared by the fields they have.</summary>
    public const int CurrentFormat = 1;

    public const int KeyIdMaxLength = 16;
    public const int SignatureLength = 64;

    // Persian text stays readable; the text goes into the database and never into a page.
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private EntrySeal()
    {
        KeyId = "";
        Content = "";
        Signature = "";
    }

    public long JournalEntryId { get; private set; }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public long FiscalYearId { get; private set; }

    /// <summary>The number of the entry: the order of the chain within the fiscal year.</summary>
    public long Number { get; private set; }

    public int Format { get; private set; }

    /// <summary>Which key signed the copy; the key itself is never in the database.</summary>
    public string KeyId { get; private set; }

    /// <summary>Every field of the entry and its lines as JSON, kept as the exact text that was signed.</summary>
    public string Content { get; private set; }

    /// <summary>The signature of the entry before; null for the first of the year.</summary>
    public string? PreviousSignature { get; private set; }

    /// <summary>HMAC-SHA256 of <see cref="SignedText"/>, in lower-case hex.</summary>
    public string Signature { get; private set; }

    /// <summary>What the signature covers. The parts before the content hold no line break, so two different copies never
    /// give the same text.</summary>
    public string SignedText => string.Create(CultureInfo.InvariantCulture, $"{Format}\n{KeyId}\n{PreviousSignature}\n{Content}");

    /// <summary>The copy of a saved <paramref name="entry"/>: its ids are part of it.</summary>
    public static EntrySeal Of(
        JournalEntry entry,
        IReadOnlyDictionary<long, string> accountCodes,
        IReadOnlyDictionary<long, FundCode> funds,
        string keyId,
        string? previousSignature,
        Func<string, string> sign)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(sign);
        if (entry.Id <= 0 || entry.TenantId <= 0 || entry.Lines.Any(l => l.Id <= 0))
        {
            throw new InvalidOperationException("An entry is sealed after it is saved.");
        }

        var seal = new EntrySeal
        {
            JournalEntryId = entry.Id,
            TenantId = entry.TenantId,
            FiscalYearId = entry.FiscalYearId,
            Number = entry.Number,
            Format = CurrentFormat,
            KeyId = keyId,
            Content = ContentOf(entry, accountCodes, funds),
            PreviousSignature = previousSignature,
        };
        seal.Signature = sign(seal.SignedText);
        return seal;
    }

    /// <summary>Whether <paramref name="entry"/> still is what was signed. Fields are compared, not text, so a later
    /// version of the JSON writer changes nothing. Call it only when the signature verifies.</summary>
    public bool IsCopyOf(JournalEntry entry, IReadOnlyDictionary<long, string> accountCodes, IReadOnlyDictionary<long, FundCode> funds)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.Id != JournalEntryId)
        {
            return false;
        }

        var current = ContentOf(entry, accountCodes, funds);
        if (string.Equals(current, Content, StringComparison.Ordinal))
        {
            return true;
        }

        using var sealedContent = JsonDocument.Parse(Content);
        using var currentContent = JsonDocument.Parse(current);
        return JsonElement.DeepEquals(sealedContent.RootElement, currentContent.RootElement);
    }

    private static string ContentOf(JournalEntry entry, IReadOnlyDictionary<long, string> accountCodes, IReadOnlyDictionary<long, FundCode> funds)
    {
        ArgumentNullException.ThrowIfNull(accountCodes);
        ArgumentNullException.ThrowIfNull(funds);
        return JsonSerializer.Serialize(
            new
            {
                Building = entry.TenantId,
                entry.FiscalYearId,
                entry.Number,
                entry.Id,
                Date = entry.EntryDate,
                Kind = entry.Kind.ToString(),
                entry.Description,
                entry.SourceType,
                entry.SourceId,
                entry.ReversesEntryId,

                // To the microsecond, which both engines keep.
                PostedAt = entry.PostedAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture),
                entry.PostedByUserId,
                entry.ManagementTermId,

                // A line that names an account or fund of nowhere was changed; it is written without a code.
                Lines = entry.Lines.OrderBy(l => l.Id).Select(l => new
                {
                    l.Id,
                    l.AccountId,
                    Account = accountCodes.GetValueOrDefault(l.AccountId),
                    l.FundId,
                    Fund = funds.TryGetValue(l.FundId, out var fund) ? fund.ToString() : null,
                    Debit = l.DebitRials,
                    Credit = l.CreditRials,
                    l.TenureId,
                    l.ManagementTermId,
                    l.BlockId,
                    l.MoneyAccountId,
                }),
            },
            Json);
    }
}
