using BuildingHub.Domain.Access;
using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.People;

/// <summary>
/// A person the manager records: an owner, a co-owner or a residency's contact (R-0002 FR-1). Only the people the
/// building deals with are recorded; residents are counted, not listed (NFR-1). A person links to at most one user
/// account, which gives the account the owner and resident roles of the person's tenures (R-0004 FR-5).
/// </summary>
public sealed class Person : TrackedEntity, ITenantOwned
{
    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public const int DisplayNameMaxLength = AccountRules.DisplayNameMaxLength;

    private Person()
    {
        DisplayName = "";
    }

    public string DisplayName { get; private set; }

    /// <summary>Stored in the normalised form of <see cref="AccountRules.NormalizePhone"/>.</summary>
    public string? Phone { get; private set; }

    public string? Email { get; private set; }

    public long? UserAccountId { get; private set; }

    public static Result<Person> Create(string? displayName, string? phone, string? email)
    {
        var person = new Person();
        var errors = person.Apply(displayName, phone, email);
        return errors.Count > 0 ? Result.Failure<Person>(errors) : person;
    }

    public IReadOnlyList<DomainError> Change(string? displayName, string? phone, string? email)
    {
        var errors = Create(displayName, phone, email).Errors;
        if (errors.Count == 0)
        {
            Apply(displayName, phone, email);
        }

        return errors;
    }

    /// <summary>Links the person to a user account; the manager's invitation does (R-0003 FR-2).</summary>
    public void LinkAccount(long userAccountId) => UserAccountId = userAccountId;

    private List<DomainError> Apply(string? displayName, string? phone, string? email)
    {
        var errors = new List<DomainError>();
        DisplayName = TextRules.RequiredText(displayName, DisplayNameMaxLength, "displayName", errors);
        Phone = null;
        if (!string.IsNullOrWhiteSpace(phone))
        {
            Phone = AccountRules.NormalizePhone(phone);
            if (Phone is null)
            {
                errors.Add(new DomainError(TextRules.InvalidFormat, "phone"));
            }
        }

        Email = string.IsNullOrWhiteSpace(email) ? null : email.Trim();
        if (Email is not null && !AccountRules.IsPlausibleEmail(Email))
        {
            errors.Add(new DomainError(TextRules.InvalidFormat, "email"));
        }

        return errors;
    }
}
