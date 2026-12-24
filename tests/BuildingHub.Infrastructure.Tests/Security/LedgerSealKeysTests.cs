using BuildingHub.Infrastructure.Security;
using Microsoft.Extensions.Configuration;

namespace BuildingHub.Infrastructure.Tests.Security;

/// <summary>The keys that sign posted entries (R-0030 FR-1, FR-4).</summary>
public sealed class LedgerSealKeysTests
{
    private const string First = "sample-first-key-of-32-characters";
    private const string Second = "sample-second-key-of-32-characters";

    [Theory]
    [Trait("AC", "R-0030.AC-4")]
    [InlineData(null)]
    [InlineData(" , ")]
    [InlineData("short")]
    [InlineData(First + ",short")]
    public void A_missing_or_short_key_stops_the_application_and_names_the_setting(string? keys)
    {
        var error = Assert.Throws<InvalidOperationException>(() => Create(keys));

        Assert.Contains("Ledger__Seal__Keys", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("short,", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_signature_verifies_only_for_its_text_and_its_key()
    {
        var keys = Create(First);
        var signature = keys.Sign("text");

        Assert.Equal(64, signature.Length);
        Assert.True(keys.Verify(keys.CurrentKeyId, "text", signature));
        Assert.False(keys.Verify(keys.CurrentKeyId, "text ", signature));
        Assert.False(keys.Verify(keys.CurrentKeyId, "text", ""));
        Assert.Null(Create(Second).Verify(keys.CurrentKeyId, "text", signature));
    }

    [Fact]
    public void The_first_key_signs_and_earlier_ones_only_verify()
    {
        var old = Create(First);
        var both = Create($" {Second} , {First} ");

        Assert.Equal(Create(Second).CurrentKeyId, both.CurrentKeyId);
        Assert.NotEqual(old.CurrentKeyId, both.CurrentKeyId);
        Assert.True(both.Verify(old.CurrentKeyId, "text", old.Sign("text")));
        Assert.DoesNotContain(old.CurrentKeyId, First, StringComparison.Ordinal);
    }

    private static LedgerSealKeys Create(string? keys) =>
        new(new ConfigurationBuilder().AddInMemoryCollection([new(LedgerSealKeys.Setting, keys)]).Build());
}
