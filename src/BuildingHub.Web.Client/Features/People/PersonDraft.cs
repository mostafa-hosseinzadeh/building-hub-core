using BuildingHub.Contracts.People;

namespace BuildingHub.Web.Client.Features.People;

/// <summary>A building record's fields as typed (ADR 0021, R-0002 FR-1): a first and a last name for a person, a
/// legal name for a company. The server normalises the mobile and checks the national code.</summary>
public sealed class PersonDraft
{
    public PartyKind Kind { get; set; } = PartyKind.Real;

    public string? FirstName { get; set; }

    public string? LastName { get; set; }

    public string? LegalName { get; set; }

    public string? Mobile { get; set; }

    public string? NationalCode { get; set; }

    public string? Email { get; set; }

    /// <summary>The names the kind needs are filled in.</summary>
    public bool IsComplete => Kind == PartyKind.Real
        ? !string.IsNullOrWhiteSpace(FirstName) && !string.IsNullOrWhiteSpace(LastName)
        : !string.IsNullOrWhiteSpace(LegalName);

    public static PersonDraft From(PartySummary party)
    {
        ArgumentNullException.ThrowIfNull(party);
        return new()
        {
            Kind = party.Kind,
            FirstName = party.FirstName,
            LastName = party.LastName,
            LegalName = party.LegalName,
            Mobile = party.Mobile,
            NationalCode = party.NationalCode,
            Email = party.Email,
        };
    }

    public bool Differs(PartySummary party)
    {
        ArgumentNullException.ThrowIfNull(party);
        return Kind != party.Kind
            || Text(FirstName) != Text(party.FirstName)
            || Text(LastName) != Text(party.LastName)
            || Text(LegalName) != Text(party.LegalName)
            || Text(Mobile) != Text(party.Mobile)
            || Text(NationalCode) != Text(party.NationalCode)
            || Text(Email) != Text(party.Email);
    }

    public SavePartyRequest ToRequest() => Kind == PartyKind.Real
        ? new(Kind, Blank(FirstName), Blank(LastName), null, Blank(Mobile), Blank(NationalCode), Blank(Email))
        : new(Kind, null, null, Blank(LegalName), Blank(Mobile), Blank(NationalCode), Blank(Email));

    private static string Text(string? text) => text?.Trim() ?? string.Empty;

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
