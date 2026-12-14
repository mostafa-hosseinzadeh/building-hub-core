using BuildingHub.Contracts.People;

namespace BuildingHub.Web.Client.Features.People;

/// <summary>A person's fields as typed (R-0002 FR-1). The server normalises the phone number.</summary>
public sealed class PersonDraft
{
    public string? DisplayName { get; set; }

    public string? Phone { get; set; }

    public string? Email { get; set; }

    public static PersonDraft From(PersonSummary person)
    {
        ArgumentNullException.ThrowIfNull(person);
        return new() { DisplayName = person.DisplayName, Phone = person.Phone, Email = person.Email };
    }

    public bool Differs(PersonSummary person)
    {
        ArgumentNullException.ThrowIfNull(person);
        return (DisplayName ?? string.Empty) != person.DisplayName
            || (Phone ?? string.Empty) != (person.Phone ?? string.Empty)
            || (Email ?? string.Empty) != (person.Email ?? string.Empty);
    }

    public SavePersonRequest ToRequest() => new(DisplayName!.Trim(), Blank(Phone), Blank(Email));

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
