using BuildingHub.Infrastructure.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace BuildingHub.Infrastructure.Tests.Security;

/// <summary>Bank numbers at rest (R-0020 NFR-2, R-0027 NFR-1). Synthetic numbers.</summary>
public sealed class BankNumberProtectorTests : IDisposable
{
    private const string Number = "IR590990000000000100200301";
    private const string Key = "sample-hmac-key-of-32-characters";

    private readonly string _folder = Directory.CreateTempSubdirectory("buildinghub-keys-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Numbers_are_kept_in_plain_text_by_default()
    {
        var stored = Create(null, null, null).Protect(Number);

        Assert.Equal((Number, Number, false, "0301"), (stored.Value, stored.LookupKey, stored.IsEncrypted, stored.Last4));
    }

    [Fact]
    public void Encrypted_numbers_hold_nothing_of_the_number_and_are_read_after_a_restart()
    {
        var stored = Create("true", Key, _folder).Protect(Number);
        var again = Create("true", Key, _folder);

        Assert.True(stored.IsEncrypted);
        Assert.DoesNotContain("0200301", stored.Value + stored.LookupKey, StringComparison.Ordinal);
        Assert.True(stored.Value.Length <= 500 && stored.LookupKey.Length == 64);
        Assert.Equal(Number, again.Reveal(stored.Value, isEncrypted: true));
        Assert.Equal([Number, stored.LookupKey], again.LookupKeys(Number));
        Assert.Single(Directory.GetFiles(_folder));
    }

    [Fact]
    public void Without_the_keys_an_encrypted_number_is_not_read()
    {
        var stored = Create("true", Key, _folder).Protect(Number);
        var other = Directory.CreateTempSubdirectory("buildinghub-keys-");
        try
        {
            Assert.Null(Create(null, null, null).Reveal(stored.Value, isEncrypted: true));
            Assert.Null(Create("true", Key, other.FullName).Reveal(stored.Value, isEncrypted: true));
        }
        finally
        {
            other.Delete(recursive: true);
        }
    }

    [Fact]
    public void Missing_or_weak_settings_stop_the_application()
    {
        Assert.Throws<InvalidOperationException>(() => Create("true", null, _folder));
        Assert.Throws<InvalidOperationException>(() => Create("true", Key, null));
        Assert.Throws<InvalidOperationException>(() => Create("true", "short", _folder));
        Assert.Throws<InvalidOperationException>(() => Create("true", Key, Path.Combine(_folder, "not-mounted")));
    }

    private static BankNumberProtector Create(string? encrypt, string? key, string? folder) => new(
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [BankNumberProtector.EncryptSetting] = encrypt,
            [BankNumberProtector.HmacKeySetting] = key,
            [BankNumberProtector.KeyRingSetting] = folder,
        }).Build(),
        NullLogger<BankNumberProtector>.Instance);
}
