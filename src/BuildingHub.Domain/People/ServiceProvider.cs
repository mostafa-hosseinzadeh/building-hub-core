using BuildingHub.Domain.Access;
using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.People;

/// <summary>A kind of service a building pays for, such as cleaning (R-0027 FR-1). Shared by all buildings: the
/// migration adds the first ones and the administrator adds more.</summary>
public sealed class ServiceCategory : TrackedEntity
{
    public const int NameMaxLength = 60;

    private ServiceCategory()
    {
        NameFa = "";
        NameEn = "";
    }

    public string NameFa { get; private set; }

    public string NameEn { get; private set; }

    public static Result<ServiceCategory> Create(string? nameFa, string? nameEn)
    {
        var errors = new List<DomainError>();
        var category = new ServiceCategory
        {
            NameFa = PersianText.Clean(TextRules.RequiredText(nameFa, NameMaxLength, "nameFa", errors)) ?? "",
            NameEn = TextRules.RequiredText(nameEn, NameMaxLength, "nameEn", errors),
        };
        return errors.Count > 0 ? Result.Failure<ServiceCategory>(errors) : category;
    }
}

/// <summary>Marks a building's record as a provider of a service (R-0027 FR-1). A record with at least one is a service
/// provider.</summary>
public sealed class PartyServiceCategory : TrackedEntity, ITenantOwned
{
    private PartyServiceCategory()
    {
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public long PartyId { get; private set; }

    public long CategoryId { get; private set; }

    public static PartyServiceCategory Of(long partyId, long categoryId) => new() { PartyId = partyId, CategoryId = categoryId };
}

/// <summary>Someone to contact at a company (R-0027 FR-3): a name, and optionally what they do and a phone.</summary>
public sealed class PartyContact : TrackedEntity, ITenantOwned
{
    public const int RoleMaxLength = 60;

    /// <summary>The most contact people a company keeps.</summary>
    public const int MaxPerParty = 20;

    private PartyContact()
    {
        Name = "";
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public long PartyId { get; private set; }

    public string Name { get; private set; }

    public string? Role { get; private set; }

    public string? Phone { get; private set; }

    public static Result<PartyContact> Create(string? name, string? role, string? phone)
    {
        var errors = new List<DomainError>();
        var contact = new PartyContact
        {
            Name = TextRules.RequiredText(name, BuildingParty.LegalNameMaxLength, "name", errors),
            Role = TextRules.OptionalText(role, RoleMaxLength, "role", errors),
            Phone = string.IsNullOrWhiteSpace(phone) ? null : AccountRules.NormalizePhone(phone),
        };
        if (contact.Phone is null && !string.IsNullOrWhiteSpace(phone))
        {
            errors.Add(new DomainError(TextRules.InvalidFormat, "phone"));
        }

        return errors.Count > 0 ? Result.Failure<PartyContact>(errors) : contact;
    }

    public void MoveToParty(long partyId) => PartyId = partyId;

    public bool HasSameData(PartyContact other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return (Name, Role, Phone) == (other.Name, other.Role, other.Phone);
    }
}
