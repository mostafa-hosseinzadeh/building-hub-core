using BuildingHub.Domain.Access;

namespace BuildingHub.Domain.Tests.Access;

public sealed class AccessCodeTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_code_is_shown_once_in_groups_of_four_and_only_its_hash_is_kept()
    {
        var (code, text) = AccessCode.Issue(7, AccessCodePurpose.PasswordReset, Now);

        Assert.Matches("^[0-9A-HJKMNP-TV-Z]{4}-[0-9A-HJKMNP-TV-Z]{4}-[0-9A-HJKMNP-TV-Z]{4}$", text);
        Assert.DoesNotContain(text.Replace("-", "", StringComparison.Ordinal), code.CodeHash, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(64, code.CodeHash.Length);
        Assert.True(code.Matches(text));
    }

    [Fact]
    public void Typing_variations_still_match()
    {
        var (code, text) = AccessCode.Issue(7, AccessCodePurpose.Invitation, Now);
        var typed = " " + text.ToLowerInvariant().Replace("-", " ", StringComparison.Ordinal).Replace('0', 'o').Replace('1', 'l') + " ";

        Assert.True(code.Matches(typed));
        Assert.False(code.Matches(text[..^1]));
        Assert.False(code.Matches(null));
        Assert.False(code.Matches(AccessCode.Issue(7, AccessCodePurpose.Invitation, Now).Text));
    }

    [Fact]
    public void Persian_digits_are_read_as_western_digits() =>
        Assert.Equal("AB12", AccessCode.Normalize("ab۱۲"));

    [Fact]
    [Trait("AC", "R-0003.AC-3")]
    public void A_reset_code_expires_after_24_hours_and_an_invitation_after_a_week()
    {
        var reset = AccessCode.Issue(7, AccessCodePurpose.PasswordReset, Now).Code;
        var invitation = AccessCode.Issue(7, AccessCodePurpose.Invitation, Now).Code;

        Assert.False(reset.IsExpired(Now.AddHours(24).AddSeconds(-1)));
        Assert.True(reset.IsExpired(Now.AddHours(24)));
        Assert.False(invitation.IsExpired(Now.AddDays(7).AddSeconds(-1)));
        Assert.True(invitation.IsExpired(Now.AddDays(7)));
    }

    [Fact]
    public void A_used_or_revoked_code_is_closed()
    {
        var used = AccessCode.Issue(7, AccessCodePurpose.PasswordReset, Now).Code;
        var revoked = AccessCode.Issue(7, AccessCodePurpose.PasswordReset, Now).Code;
        used.Use(Now);
        revoked.Revoke(Now);

        Assert.False(used.IsOpen);
        Assert.False(revoked.IsOpen);
    }
}
