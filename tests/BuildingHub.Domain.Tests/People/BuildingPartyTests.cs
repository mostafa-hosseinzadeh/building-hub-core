using BuildingHub.Domain.People;

namespace BuildingHub.Domain.Tests.People;

public sealed class BuildingPartyTests
{
    private static PartyInput Real(string? first = "Sample", string? last = "Owner", string? mobile = null, string? code = null, string? email = null) =>
        new(PartyKind.Real, first, last, null, mobile, code, email);

    [Fact]
    public void A_person_has_a_first_and_last_name_and_optional_contacts_stored_normalized()
    {
        var party = BuildingParty.Create(Real(" Sample ", " Owner ", "+98 912 000 0099", "۰۰۱۲۳۴۵۶۷۹")).Value;

        Assert.Equal("Sample Owner", party.DisplayName);
        Assert.Equal("+989120000099", party.Mobile);
        Assert.Equal("0012345679", party.NationalCode);
        Assert.Null(party.Email);
        Assert.False(party.IsLinked);
    }

    [Fact]
    public void A_company_has_a_legal_name_and_an_11_digit_national_id()
    {
        var party = BuildingParty.Create(new PartyInput(PartyKind.Legal, null, null, "Sample Lift Co", null, "10100000006", null)).Value;

        Assert.Equal("Sample Lift Co", party.DisplayName);
        Assert.Equal("10100000006", party.NationalCode);
        Assert.Null(party.FirstName);
    }

    [Fact]
    public void Names_are_required_for_the_kind_and_contacts_must_be_plausible()
    {
        var real = BuildingParty.Create(Real(" ", null, "12ab", "0012345678", "not-an-email"));
        var legal = BuildingParty.Create(new PartyInput(PartyKind.Legal, "Sample", null, null, null, "0012345679", null));

        Assert.Contains(real.Errors, e => e.Field == "firstName" && e.Code == "validation.required");
        Assert.Contains(real.Errors, e => e.Field == "lastName" && e.Code == "validation.required");
        Assert.Contains(real.Errors, e => e.Field == "mobile" && e.Code == "validation.invalid_format");
        Assert.Contains(real.Errors, e => e.Field == "nationalCode" && e.Code == "validation.invalid_format");
        Assert.Contains(real.Errors, e => e.Field == "email" && e.Code == "validation.invalid_format");
        Assert.Contains(legal.Errors, e => e.Field == "legalName" && e.Code == "validation.required");
        Assert.Contains(legal.Errors, e => e.Field == "firstName" && e.Code == "validation.not_applicable");
        // A 10-digit national code is not a company's national ID.
        Assert.Contains(legal.Errors, e => e.Field == "nationalCode");
    }

    [Fact]
    public void A_failed_change_keeps_the_old_values()
    {
        var party = BuildingParty.Create(Real(email: "owner@example.org")).Value;

        Assert.NotEmpty(party.Change(Real(first: "")));

        Assert.Equal("Sample Owner", party.DisplayName);
        Assert.Equal("owner@example.org", party.Email);
    }

    [Fact]
    public void A_linked_record_keeps_the_verified_name_and_mobile_but_its_other_details_change()
    {
        var party = BuildingParty.Create(Real(mobile: "09120000001")).Value;
        party.Link(7, "Reza", "Azmayeshi", "+989120000001");

        var refused = party.Change(Real("Nasrin", "Farzi", "09120000002"));
        var allowed = party.Change(Real("Reza", "Azmayeshi", "+989120000001", "0012345679", "reza@example.org"));

        Assert.Contains(refused, e => e.Code == PartyErrors.NameChangeNotAllowed && e.Field == "firstName");
        Assert.Contains(refused, e => e.Code == PartyErrors.LinkedChangeNotAllowed && e.Field == "mobile");
        Assert.Empty(allowed);
        Assert.Equal("Reza Azmayeshi", party.DisplayName);
        Assert.Equal("0012345679", party.NationalCode);

        party.Unlink();
        Assert.Empty(party.Change(Real("Nasrin", "Farzi")));
    }

    [Theory]
    [InlineData("0012345679", true)]
    [InlineData("0123456789", true)]
    [InlineData("001-234567-9", true)]
    [InlineData("0012345678", false)]
    [InlineData("1111111111", false)]
    [InlineData("123456789", false)]
    public void National_codes_are_checked_by_their_check_digit(string code, bool valid) =>
        Assert.Equal(valid, NationalNumbers.NormalizeNationalCode(code) is not null);

    [Theory]
    [InlineData("10100000006", true)]
    [InlineData("10100000007", false)]
    [InlineData("1010000000", false)]
    public void National_ids_of_companies_are_checked_by_their_check_digit(string id, bool valid) =>
        Assert.Equal(valid, NationalNumbers.NormalizeLegalId(id) is not null);

    [Fact]
    [Trait("Fault", "ADR-0021.3")]
    public void An_acceptance_under_another_name_waits_and_a_new_mobile_drops_it()
    {
        var party = BuildingParty.Create(Real(mobile: "0912 000 0003")).Value;

        party.AwaitConfirmation(41);

        Assert.Equal(41, party.PendingPersonId);
        Assert.False(party.IsLinked);
        Assert.Empty(party.Change(Real(first: "Renamed", mobile: "0912 000 0003")));
        Assert.Equal(41, party.PendingPersonId);
        Assert.Empty(party.Change(Real(mobile: "0912 000 0004")));
        Assert.Null(party.PendingPersonId);
    }

    [Fact]
    [Trait("AC", "R-0023.AC-6")]
    public void Releasing_a_number_ends_the_link_and_keeps_the_name()
    {
        var party = BuildingParty.Create(Real(mobile: "0912 000 0003")).Value;
        party.Link(41, "Sample", "Owner", "+989120000003");

        Assert.Empty(party.ReleaseNumber("0912 000 0005"));

        Assert.Equal((null, null, "+989120000005", "Sample Owner"), (party.PersonId, party.PendingPersonId, party.Mobile, party.DisplayName));
        Assert.True(party.IsInvitable);
        Assert.Equal("parties.same_mobile", Assert.Single(party.ReleaseNumber("+98 912 000 0005")).Code);
        Assert.Equal("validation.invalid_format", Assert.Single(party.ReleaseNumber("12")).Code);
        Assert.Empty(party.ReleaseNumber(null));
        Assert.Null(party.Mobile);
        Assert.False(party.IsInvitable);
    }

    [Fact]
    public void Only_an_unlinked_person_with_a_mobile_can_be_an_invitation()
    {
        Assert.True(BuildingParty.Create(Real(mobile: "0912 000 0003")).Value.IsInvitable);
        Assert.False(BuildingParty.Create(Real()).Value.IsInvitable);
        Assert.False(BuildingParty.Create(new PartyInput(PartyKind.Legal, null, null, "Sample Lift Co", "0912 000 0003", null, null)).Value.IsInvitable);
        var linked = BuildingParty.Create(Real(mobile: "0912 000 0003")).Value;
        linked.Link(41, "Sample", "Owner", "+989120000003");
        Assert.False(linked.IsInvitable);
    }
}
