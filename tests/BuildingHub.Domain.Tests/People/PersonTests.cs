using BuildingHub.Domain.People;

namespace BuildingHub.Domain.Tests.People;

public sealed class PersonTests
{
    [Fact]
    public void Phone_numbers_are_stored_normalized_and_contacts_are_optional()
    {
        var person = Person.Create("  Sample Owner ", "+98 912 000 0099", null).Value;

        Assert.Equal("Sample Owner", person.DisplayName);
        Assert.Equal("+989120000099", person.Phone);
        Assert.Null(person.Email);
        Assert.Null(person.UserAccountId);
    }

    [Fact]
    public void A_name_is_required_and_contacts_must_be_plausible()
    {
        var result = Person.Create(" ", "12ab", "not-an-email");

        Assert.Contains(result.Errors, e => e.Field == "displayName" && e.Code == "validation.required");
        Assert.Contains(result.Errors, e => e.Field == "phone" && e.Code == "validation.invalid_format");
        Assert.Contains(result.Errors, e => e.Field == "email" && e.Code == "validation.invalid_format");
    }

    [Fact]
    public void A_failed_change_keeps_the_old_values()
    {
        var person = Person.Create("Sample Owner", null, "owner@example.org").Value;

        Assert.NotEmpty(person.Change("", null, null));

        Assert.Equal("Sample Owner", person.DisplayName);
        Assert.Equal("owner@example.org", person.Email);
    }
}
