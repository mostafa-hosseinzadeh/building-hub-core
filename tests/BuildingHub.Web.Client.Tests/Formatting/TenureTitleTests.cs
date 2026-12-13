using BuildingHub.Contracts.People;
using BuildingHub.Web.Client.Formatting;
using BuildingHub.Web.Client.Resources;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace BuildingHub.Web.Client.Tests.Formatting;

public sealed class TenureTitleTests
{
    private static TenureSummary Residency(string? contact) =>
        new(1, 5, "5", TenureKind.Residency, new DateOnly(2024, 3, 20), null, contact is null ? null : 7, contact, []);

    [Theory]
    [Trait("AC", "R-0002.AC-4")]
    [InlineData("en", "Resident of apartment 5")]
    [InlineData("fa", "ساکن واحد ۵")]
    public void A_residency_without_a_contact_is_titled_by_its_apartment(string language, string expected)
    {
        using var context = new Context(language);

        Assert.Equal(expected, TenureTitle.Format(Residency(null), context.Text));
    }

    [Fact]
    public void A_known_contact_or_the_co_owners_name_the_tenure()
    {
        using var context = new Context("fa");
        var ownership = Residency(null) with
        {
            Kind = TenureKind.Ownership,
            CoOwners = [new(7, "Sample Owner A", 60m), new(8, "Sample Owner B", 40m)],
        };

        Assert.Equal("Sample Resident", TenureTitle.Format(Residency("Sample Resident"), context.Text));
        Assert.Equal("Sample Owner A، Sample Owner B", TenureTitle.Format(ownership, context.Text));
    }

    private sealed class Context(string language) : ClientTestContext(language)
    {
        public IStringLocalizer<Strings> Text => Services.GetRequiredService<IStringLocalizer<Strings>>();
    }
}
