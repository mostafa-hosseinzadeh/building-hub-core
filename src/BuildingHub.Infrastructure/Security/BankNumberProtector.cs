using System.Security.Cryptography;
using System.Text;
using BuildingHub.Application.People;
using BuildingHub.Domain.People;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace BuildingHub.Infrastructure.Security;

/// <summary>
/// Bank numbers at rest (R-0020 NFR-2, docs/security/README.md). Encrypted ones use ASP.NET Data Protection with a key
/// ring of its own, in the mounted folder <c>DataProtection:KeyRingPath</c>: the application's other keys are in the
/// database, where they would protect nothing from someone holding a copy of it. Both keys may stay configured while
/// encryption is off, so that rows can be converted back.
/// </summary>
public sealed partial class BankNumberProtector : IBankNumberProtector
{
    public const string EncryptSetting = "Security:BankIdentifiers:EncryptAtRest";
    public const string HmacKeySetting = "Security:BankIdentifiers:HmacKey";
    public const string KeyRingSetting = "DataProtection:KeyRingPath";
    public const int HmacKeyMinLength = 32;

    private readonly ILogger<BankNumberProtector> _logger;
    private readonly byte[]? _hmacKey;
    private readonly IDataProtector? _protector;

    /// <summary>Reads the settings; wrong or missing ones stop the application at start-up (CONF rules).</summary>
    public BankNumberProtector(IConfiguration configuration, ILogger<BankNumberProtector> logger)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        _logger = logger;
        Encrypts = configuration.GetValue(EncryptSetting, false);
        var key = configuration[HmacKeySetting];
        var folder = configuration[KeyRingSetting];
        if (Encrypts && (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(folder)))
        {
            throw new InvalidOperationException($"{EncryptSetting} needs {HmacKeySetting} and {KeyRingSetting}.");
        }

        if (!string.IsNullOrWhiteSpace(key))
        {
            _hmacKey = key.Length >= HmacKeyMinLength
                ? Encoding.UTF8.GetBytes(key)
                : throw new InvalidOperationException($"{HmacKeySetting} needs at least {HmacKeyMinLength} characters.");
        }

        if (!string.IsNullOrWhiteSpace(folder))
        {
            // Not created when missing: a folder that was not mounted would lose the keys with the container.
            if (!Directory.Exists(folder))
            {
                throw new InvalidOperationException($"The folder of {KeyRingSetting} does not exist.");
            }

            // One key for good, so a single copy of the folder restores every number.
            _protector = DataProtectionProvider
                .Create(new DirectoryInfo(folder), ring => ring.SetApplicationName("BuildingHub").SetDefaultKeyLifetime(TimeSpan.FromDays(36500)))
                .CreateProtector("BuildingHub.BankIdentifiers.v1");
        }
    }

    /// <inheritdoc/>
    public bool Encrypts { get; }

    /// <inheritdoc/>
    public StoredBankNumber Protect(string number)
    {
        ArgumentNullException.ThrowIfNull(number);
        var last4 = number[^4..];
        return Encrypts
            ? new StoredBankNumber(Hash(number), _protector!.Protect(number), true, last4)
            : new StoredBankNumber(number, number, false, last4);
    }

    /// <inheritdoc/>
    public string? Reveal(string value, bool isEncrypted)
    {
        if (!isEncrypted)
        {
            return value;
        }

        try
        {
            if (_protector is not null)
            {
                return _protector.Unprotect(value);
            }

            LogUnreadable(_logger, null);
        }
        catch (CryptographicException e)
        {
            LogUnreadable(_logger, e);
        }

        return null;
    }

    /// <inheritdoc/>
    public IReadOnlyList<string> LookupKeys(string number) => _hmacKey is null ? [number] : [number, Hash(number)];

    private string Hash(string number) => Convert.ToHexStringLower(HMACSHA256.HashData(_hmacKey!, Encoding.UTF8.GetBytes(number)));

    [LoggerMessage(Level = LogLevel.Error, Message = "A bank number cannot be decrypted: DataProtection:KeyRingPath is not set or lacks its key.")]
    private static partial void LogUnreadable(ILogger logger, Exception? exception);
}
