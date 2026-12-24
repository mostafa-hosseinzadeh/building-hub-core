using BuildingHub.Domain.Common;
using BuildingHub.Domain.People;

namespace BuildingHub.Domain.Tests.People;

/// <summary>Bank numbers and payment details (R-0020 FR-2, FR-3; R-0027 FR-4). Synthetic numbers of a bank that does
/// not exist.</summary>
public sealed class PaymentDetailTests
{
    [Theory]
    [Trait("AC", "R-0020.AC-1")]
    [InlineData(BankNumberKind.Card, "۶۰۳۷ ۹۹۱۲ ۳۴۵۶ ۷۸۹۰.", "6037991234567890")]
    [InlineData(BankNumberKind.Card, "9999-0000-0000-1234", "9999000000001234")]
    [InlineData(BankNumberKind.Iban, "ir59 0990 0000 0000 0100 2003 01.", "IR590990000000000100200301")]
    [InlineData(BankNumberKind.Account, " ٠١٠٠-٢٠٠٣ ", "01002003")]
    [InlineData(BankNumberKind.Card, "9999 0000 0000 123", null)]
    [InlineData(BankNumberKind.Card, "9999 0000 0000 123x", null)]
    [InlineData(BankNumberKind.Iban, "590990000000000100200301", null)]
    [InlineData(BankNumberKind.Account, "1234", null)]
    [InlineData(BankNumberKind.Account, " ", null)]
    public void Numbers_are_normalized(BankNumberKind kind, string text, string? expected) =>
        Assert.Equal(expected, BankNumbers.Normalize(kind, text));

    [Theory]
    [Trait("AC", "R-0020.AC-5")]
    [InlineData(BankNumberKind.Iban, "IR590990000000000100200301", true)]
    [InlineData(BankNumberKind.Iban, "IR590990000000000100200309", false)]
    [InlineData(BankNumberKind.Iban, "IR000000000000000000000000", false)]
    [InlineData(BankNumberKind.Card, "6219860000000019", true)]
    [InlineData(BankNumberKind.Card, "6219860000000018", false)]
    [InlineData(BankNumberKind.Account, "12345", true)]
    public void Check_digits_are_told_apart(BankNumberKind kind, string number, bool valid) =>
        Assert.Equal(valid, BankNumbers.HasValidCheckDigits(kind, number));

    [Theory]
    [InlineData("IR590990000000000100200301", "0301")]
    [InlineData("12345", "2345")]
    public void The_last_four_characters_stand_for_a_masked_number(string number, string expected) =>
        Assert.Equal(expected, BankNumbers.Last4(number));

    [Fact]
    public void An_account_number_needs_its_bank_and_the_others_take_none()
    {
        var account = PaymentDetail.Check(BankNumberKind.Account, "01002003", null, "علي رضايي");
        var card = PaymentDetail.Check(BankNumberKind.Card, "9999000000001234", "Sample Bank", null);
        var good = PaymentDetail.Check(BankNumberKind.Account, "01002003", " Sample Bank ", "علي رضايي");

        Assert.Equal([(TextRules.Required, "bankName")], account.Errors.Select(e => (e.Code, e.Field!)));
        Assert.Equal([(PeopleErrors.NotApplicable, "bankName"), (TextRules.Required, "holderName")], card.Errors.Select(e => (e.Code, e.Field!)));
        Assert.Equal("kind", Assert.Single(PaymentDetail.Check((BankNumberKind)99, "12345", null, "Sample Holder").Errors).Field);
        Assert.Equal(("Sample Bank", "علی رضایی"), (good.Value.BankName!, good.Value.HolderName));
    }

    [Theory]
    [InlineData("شركت آسانسور نمونه", "شرکت‌آسانسور نمونه")]
    [InlineData("علي رضايي", "علی  رضایی")]
    [InlineData("خدمات تأسيسات", "خدمات تاسیسات")]
    [InlineData("شرکة ۲۱", "شرکه 21")]
    [InlineData("Sample LIFT", "samplelift")]
    public void Names_are_searched_whatever_their_letter_forms_and_spacing(string a, string b) =>
        Assert.Equal(PersianText.SearchKey(a), PersianText.SearchKey(b));

    [Fact]
    public void A_company_has_a_phone_and_an_address_and_a_person_has_neither()
    {
        var company = BuildingParty.Create(new PartyInput(PartyKind.Legal, null, null, "Sample Lift Co", null, null, null)).Value;
        var person = BuildingParty.Create(new PartyInput(PartyKind.Real, "Sample", "Cleaner", null, null, null, null)).Value;

        Assert.Empty(company.SetCompanyContact("۰۲۱ ۰۰۰۰ ۰۱۰۱", " 1 Sample St. "));
        Assert.Equal(("+982100000101", "1 Sample St."), (company.Phone, company.Address));
        Assert.Equal("phone", Assert.Single(company.SetCompanyContact("12ab", null)).Field);
        Assert.Equal(["phone", "address"], person.SetCompanyContact("02100000101", "x").Select(e => e.Field!));
        Assert.Equal("samplelift" + "co", company.SearchName);
    }
}
