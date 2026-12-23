using BuildingHub.Domain.People;

namespace BuildingHub.Application.People;

/// <summary>Turns bank numbers into what the database keeps and back (R-0020 NFR-2, R-0027 NFR-1): plain text, or
/// encrypted with an HMAC to find them by when <c>Security:BankIdentifiers:EncryptAtRest</c> is on.</summary>
public interface IBankNumberProtector
{
    /// <summary>Whether new numbers are encrypted; <see cref="BankIdentifierEncryptionJob"/> converts the others.</summary>
    bool Encrypts { get; }

    /// <summary>What to store for a normalised number.</summary>
    StoredBankNumber Protect(string number);

    /// <summary>The number stored as <paramref name="value"/>, or null, with an error in the log, when it was encrypted
    /// with keys that are missing now.</summary>
    string? Reveal(string value, bool isEncrypted);

    /// <summary>Every <see cref="StoredBankNumber.LookupKey"/> the number may be stored under, so numbers are found
    /// while stored ones are being converted.</summary>
    IReadOnlyList<string> LookupKeys(string number);
}
