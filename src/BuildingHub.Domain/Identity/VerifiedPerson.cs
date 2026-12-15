using BuildingHub.Domain.Access;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.People;

namespace BuildingHub.Domain.Identity;

/// <summary>
/// A verified person (<c>Identity.Person</c>, central, ADR 0021 point 1): someone who proved holding a mobile through
/// the platform bot, or whom the administrator verified by hand. The verified mobile is unique, as is the national
/// code when given. A person owns at most one account (<see cref="UserAccountId"/>); building records link to the
/// person only when the person accepts their invitation.
/// </summary>
public sealed class VerifiedPerson : TrackedEntity
{
    private VerifiedPerson()
    {
        Mobile = "";
        FirstName = "";
        LastName = "";
    }

    /// <summary>In the normalised form of <see cref="AccountRules.NormalizePhone"/>.</summary>
    public string Mobile { get; private set; }

    public string FirstName { get; private set; }

    public string LastName { get; private set; }

    public string? NationalCode { get; private set; }

    public long? UserAccountId { get; private set; }

    public DateTimeOffset VerifiedAt { get; private set; }

    public string DisplayName => $"{FirstName} {LastName}";

    public static Result<VerifiedPerson> Create(string? mobile, string? firstName, string? lastName, DateTimeOffset verifiedAt)
    {
        var errors = new List<DomainError>();
        var person = new VerifiedPerson
        {
            FirstName = TextRules.RequiredText(firstName, BuildingParty.NameMaxLength, "firstName", errors),
            LastName = TextRules.RequiredText(lastName, BuildingParty.NameMaxLength, "lastName", errors),
            VerifiedAt = verifiedAt,
        };
        var normalized = AccountRules.NormalizePhone(mobile);
        if (normalized is null)
        {
            errors.Add(new DomainError(string.IsNullOrWhiteSpace(mobile) ? TextRules.Required : TextRules.InvalidFormat, "mobile"));
        }
        else
        {
            person.Mobile = normalized;
        }

        return errors.Count > 0 ? Result.Failure<VerifiedPerson>(errors) : person;
    }

    public void AttachAccount(long userAccountId) => UserAccountId = userAccountId;
}

/// <summary>How many mobile lookups a user made on one day of the platform's calendar (R-0023 FR-6, AC-5).</summary>
public sealed class MobileLookupDay
{
    private MobileLookupDay()
    {
    }

    public MobileLookupDay(long userId, DateOnly day)
    {
        UserId = userId;
        Day = day;
    }

    public long UserId { get; private set; }

    public DateOnly Day { get; private set; }

    public int Count { get; private set; }
}
