using BuildingHub.Contracts.People;
using BuildingHub.Web.Client.Features.People;

namespace BuildingHub.Web.Client.Features.Treasury;

/// <summary>A contact person of a company, as typed.</summary>
public sealed class ContactDraft
{
    public string? Name { get; set; }

    public string? Role { get; set; }

    public string? Phone { get; set; }

    public bool IsEmpty => string.IsNullOrWhiteSpace(Name) && string.IsNullOrWhiteSpace(Role) && string.IsNullOrWhiteSpace(Phone);
}

/// <summary>A provider as typed (R-0027 FR-1 to FR-3): the building's record of a person or company, with its services
/// and, for a company, phone, address and contact people.</summary>
public sealed class ProviderDraft
{
    /// <summary>As many as the server takes.</summary>
    public const int MaxContacts = 20;

    private readonly HashSet<long> _services = [];

    /// <summary>The record that is or becomes the provider; null for a new one.</summary>
    public long? Id { get; private set; }

    public PersonDraft Party { get; private set; } = new();

    /// <summary>The name and mobile are the linked person's own.</summary>
    public bool Linked { get; private set; }

    public string? Phone { get; set; }

    public string? Address { get; set; }

    public List<ContactDraft> Contacts { get; } = [];

    public bool IsCompany => Party.Kind == PartyKind.Legal;

    public bool HasServices => _services.Count > 0;

    public bool IsComplete => Party.IsComplete && HasServices && Contacts.All(c => c.IsEmpty || !string.IsNullOrWhiteSpace(c.Name));

    public static ProviderDraft New(PartyKind kind)
    {
        var draft = new ProviderDraft { Party = new PersonDraft { Kind = kind } };
        if (kind == PartyKind.Legal)
        {
            draft.Contacts.Add(new ContactDraft());
        }

        return draft;
    }

    /// <summary>Makes a record of the building a provider.</summary>
    public static ProviderDraft Of(PartySummary party)
    {
        ArgumentNullException.ThrowIfNull(party);
        return new ProviderDraft { Id = party.Id, Party = PersonDraft.From(party), Linked = party.Linked };
    }

    public static ProviderDraft Of(ProviderDetails provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        var draft = Of(provider.Party);
        (draft.Phone, draft.Address) = (provider.Phone, provider.Address);
        draft.Contacts.AddRange(provider.Contacts.Select(c => new ContactDraft { Name = c.Name, Role = c.Role, Phone = c.Phone }));
        draft._services.UnionWith(provider.Categories.Select(c => c.Id));
        return draft;
    }

    /// <summary>Takes another record of the building and keeps the services chosen so far.</summary>
    public ProviderDraft With(PartySummary party)
    {
        var draft = Of(party);
        draft._services.UnionWith(_services);
        return draft;
    }

    /// <summary>An empty form with the services chosen so far.</summary>
    public ProviderDraft Again(PartyKind kind)
    {
        var draft = New(kind);
        draft._services.UnionWith(_services);
        return draft;
    }

    public bool HasService(long id) => _services.Contains(id);

    public void SetService(long id, bool on) => _ = on ? _services.Add(id) : _services.Remove(id);

    public SaveProviderRequest ToRequest() => new(
        Party.ToRequest(),
        IsCompany ? Blank(Phone) : null,
        IsCompany ? Blank(Address) : null,
        [.. _services.Order()],
        [.. Sent.Select(c => new ProviderContact(Blank(c.Name), Blank(c.Role), Blank(c.Phone)))]);

    /// <summary>The place of a contact among the ones sent, by which the server names its errors; below zero for an empty
    /// one.</summary>
    public int IndexOf(ContactDraft contact) => Sent.ToList().IndexOf(contact);

    private IEnumerable<ContactDraft> Sent => IsCompany ? Contacts.Where(c => !c.IsEmpty) : [];

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
