using BuildingHub.Domain.Access;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.People;

namespace BuildingHub.Domain.Identity;

/// <summary>How a person proved holding their mobile (ADR 0021 point 2).</summary>
public enum VerificationMethod
{
    /// <summary>They shared their own contact in the platform bot (step T.3b).</summary>
    Messenger,

    /// <summary>The administrator checked the number outside the system, on a ticket (fault 9).</summary>
    Manual,
}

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
        FirstName = "";
        LastName = "";
    }

    /// <summary>In the normalised form of <see cref="AccountRules.NormalizePhone"/>; null after the number moved to
    /// another messenger account, until the person verifies a new one (ADR 0021 point 7).</summary>
    public string? Mobile { get; private set; }

    /// <summary>When the mobile was last taken away by a number move; null while it is verified.</summary>
    public DateTimeOffset? MobileReleasedAt { get; private set; }

    public string FirstName { get; private set; }

    public string LastName { get; private set; }

    public string? NationalCode { get; private set; }

    public long? UserAccountId { get; private set; }

    public DateTimeOffset VerifiedAt { get; private set; }

    public VerificationMethod Method { get; private set; }

    /// <summary>The person this one was merged into by the administrator (ADR 0021 point 9); kept for the audit trail,
    /// with no mobile and a locked account.</summary>
    public long? MergedIntoId { get; private set; }

    public string DisplayName => $"{FirstName} {LastName}";

    public static Result<VerifiedPerson> Create(
        string? mobile,
        string? firstName,
        string? lastName,
        DateTimeOffset verifiedAt,
        VerificationMethod method = VerificationMethod.Messenger)
    {
        var errors = new List<DomainError>();
        var person = new VerifiedPerson
        {
            FirstName = TextRules.RequiredText(firstName, BuildingParty.NameMaxLength, "firstName", errors),
            LastName = TextRules.RequiredText(lastName, BuildingParty.NameMaxLength, "lastName", errors),
            VerifiedAt = verifiedAt,
            Method = method,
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

    /// <summary>The number moved to another messenger account: this person keeps their account, links and
    /// memberships, but no longer holds a verified mobile (ADR 0021 point 7).</summary>
    public void ReleaseMobile(DateTimeOffset now)
    {
        Mobile = null;
        MobileReleasedAt = now;
    }

    /// <summary>The person proved <paramref name="mobile"/> (normalised) in the bot: after a move, or through the
    /// messenger's own change of number on the same messenger account.</summary>
    public void VerifyMobile(string mobile, DateTimeOffset now, VerificationMethod method)
    {
        Mobile = mobile;
        MobileReleasedAt = null;
        VerifiedAt = now;
        Method = method;
    }

    /// <summary>Merged into <paramref name="survivorId"/>: this person gives up their mobile, which the survivor takes.</summary>
    public void MergeInto(long survivorId, DateTimeOffset now)
    {
        Mobile = null;
        MobileReleasedAt = now;
        MergedIntoId = survivorId;
    }
}

public static class IdentityErrors
{
    /// <summary>A verified person already holds the mobile. A number moves to another person only through the bot
    /// (R-0023 FR-12), and the administrator merges two verified persons there (step T.3b).</summary>
    public const string MobileAlreadyVerified = "identity.mobile_already_verified";

    /// <summary>The account already belongs to a verified person.</summary>
    public const string AccountAlreadyVerified = "identity.account_already_verified";

    /// <summary>The merge is not open any more: approved, refused, or one of the persons changed meanwhile.</summary>
    public const string MergeNotOpen = "identity.merge_not_open";

    /// <summary>The signed-in account has no verified person to keep, so there is nothing to merge into: it verifies
    /// with the connect link instead.</summary>
    public const string NothingToMerge = "identity.nothing_to_merge";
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
