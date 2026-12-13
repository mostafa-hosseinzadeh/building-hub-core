using BuildingHub.Domain.Access;

namespace BuildingHub.Domain.Tests.Access;

public sealed class AccountRulesTests
{
    [Theory]
    [InlineData("09121234567", "+989121234567")]
    [InlineData("0912 123 4567", "+989121234567")]
    [InlineData("0912-123-4567", "+989121234567")]
    [InlineData("9121234567", "+989121234567")]
    [InlineData("+98 912 123 4567", "+989121234567")]
    [InlineData("00989121234567", "+989121234567")]
    [InlineData("۰۹۱۲۱۲۳۴۵۶۷", "+989121234567")]
    [InlineData("٠٩١٢١٢٣٤٥٦٧", "+989121234567")]
    [InlineData("+44 20 7946 0000", "+442079460000")]
    [InlineData("0044 20 7946 0000", "+442079460000")]
    [InlineData("021 8888 0000", "+982188880000")]
    public void Phone_numbers_are_stored_in_international_form(string input, string expected) =>
        Assert.Equal(expected, AccountRules.NormalizePhone(input));

    [Theory]
    [InlineData("")]
    [InlineData("1234567")]
    [InlineData("0912abc4567")]
    [InlineData("+1234567890123456")]
    [InlineData("++989121234567")]
    [InlineData("0912123456")]
    [InlineData("+98912123456789")]
    [InlineData("44207946000")]
    [InlineData("+0912")]
    public void Implausible_phone_numbers_are_refused(string input) =>
        Assert.Null(AccountRules.NormalizePhone(input));

    [Fact]
    public void Masked_phone_numbers_show_the_last_four_digits() =>
        Assert.Equal("…4567", AccountRules.MaskPhone("+989121234567"));

    [Theory]
    [InlineData("admin", true)]
    [InlineData("sara.k-2", true)]
    [InlineData("ab", false)]
    [InlineData("9120000001", false)]
    [InlineData("Admin", false)]
    [InlineData("admin user", false)]
    [InlineData("_admin", false)]
    public void User_names_start_with_a_letter_and_never_look_like_phone_numbers(string userName, bool valid) =>
        Assert.Equal(valid, AccountRules.IsValidUserName(userName));

    [Theory]
    [InlineData(Role.Administrator, true)]
    [InlineData(Role.Manager, true)]
    [InlineData(Role.IncomingManager, true)]
    [InlineData(Role.Auditor, true)]
    [InlineData(Role.PastManager, false)]
    [InlineData(Role.Owner, false)]
    [InlineData(Role.Resident, false)]
    public void Privileged_roles_require_totp(Role role, bool required) =>
        Assert.Equal(required, RoleRules.RequiresTotp(role));
}
