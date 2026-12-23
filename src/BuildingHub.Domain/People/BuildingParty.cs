using BuildingHub.Domain.Access;
using BuildingHub.Domain.Common;

namespace BuildingHub.Domain.People;

/// <summary>A natural person (حقیقی) or a company or organisation (حقوقی).</summary>
public enum PartyKind
{
    Real,
    Legal,
}

/// <summary>The fields of a building record as the manager enters them. A Real record has a first and a last name and
/// no legal name; a Legal record has a legal name only.</summary>
public sealed record PartyInput(
    PartyKind Kind,
    string? FirstName,
    string? LastName,
    string? LegalName,
    string? Mobile,
    string? NationalCode,
    string? Email);

/// <summary>
/// A building's own record of a person or company (ADR 0021, revised; R-0023 FR-6): an owner, a co-owner, a
/// residency's contact. Its mobile is not verified, and the manager edits the record freely while it is unlinked. A
/// Real record may be linked to one verified person (<see cref="PersonId"/>) once that person accepts the building's
/// invitation; from then on the name and mobile are the verified person's and the building cannot change them.
/// </summary>
public sealed class BuildingParty : TrackedEntity, ITenantOwned
{
    public const int NameMaxLength = 100;

    public const int LegalNameMaxLength = AccountRules.DisplayNameMaxLength;

    public const int AddressMaxLength = 500;

    private BuildingParty()
    {
        DisplayName = "";
        SearchName = "";
    }

    /// <inheritdoc/>
    public long TenantId { get; private set; }

    public PartyKind Kind { get; private set; }

    public string? FirstName { get; private set; }

    public string? LastName { get; private set; }

    public string? LegalName { get; private set; }

    /// <summary>"First Last" for a Real record, the legal name for a Legal one; kept for lists, search and sorting.
    /// It is the building's own copy, so the record still reads correctly if it is unlinked later.</summary>
    public string DisplayName { get; private set; }

    /// <summary><see cref="DisplayName"/> as <see cref="PersianText.SearchKey"/> reads it, so a search ignores letter
    /// forms and spacing (R-0027 FR-3).</summary>
    public string SearchName { get; private set; }

    /// <summary>Not verified; stored in the normalised form of <see cref="AccountRules.NormalizePhone"/>.</summary>
    public string? Mobile { get; private set; }

    /// <summary>The national code (کد ملی, 10 digits) of a Real record or the national ID (شناسه ملی, 11 digits) of a
    /// Legal one; checked, not unique.</summary>
    public string? NationalCode { get; private set; }

    public string? Email { get; private set; }

    /// <summary>A company's phone, of any kind, normalised like a mobile (R-0027 FR-3). A person has a mobile only.</summary>
    public string? Phone { get; private set; }

    /// <summary>A company's address (R-0027 FR-3).</summary>
    public string? Address { get; private set; }

    /// <summary>The verified person this record is linked to (<c>Identity.Person</c>), or null.</summary>
    public long? PersonId { get; private set; }

    public bool IsLinked => PersonId is not null;

    /// <summary>The verified person who accepted the record's invitation under a different name, waiting for the
    /// manager's confirmation (ADR 0021 point 4, fault 3); null otherwise.</summary>
    public long? PendingPersonId { get; private set; }

    /// <summary>True when the record can be an invitation, given that it has a role in the building: an unlinked Real
    /// record with a mobile (ADR 0021 point 4).</summary>
    public bool IsInvitable => Kind == PartyKind.Real && Mobile is not null && PersonId is null;

    public static Result<BuildingParty> Create(PartyInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var party = new BuildingParty();
        var errors = party.Apply(input);
        return errors.Count > 0 ? Result.Failure<BuildingParty>(errors) : party;
    }

    /// <summary>Changes the record. A linked record keeps its kind, name and mobile, which belong to the verified
    /// person (R-0023 FR-9b, AC-7); its national code and email stay the building's.</summary>
    public IReadOnlyList<DomainError> Change(PartyInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var check = Create(input);
        if (!check.IsSuccess)
        {
            return check.Errors;
        }

        var candidate = check.Value;
        if (IsLinked)
        {
            var errors = new List<DomainError>();
            if (candidate.Kind != Kind)
            {
                errors.Add(new DomainError(PartyErrors.LinkedChangeNotAllowed, "kind"));
            }

            if (candidate.FirstName != FirstName)
            {
                errors.Add(new DomainError(PartyErrors.NameChangeNotAllowed, "firstName"));
            }

            if (candidate.LastName != LastName)
            {
                errors.Add(new DomainError(PartyErrors.NameChangeNotAllowed, "lastName"));
            }

            if (candidate.Mobile != Mobile)
            {
                errors.Add(new DomainError(PartyErrors.LinkedChangeNotAllowed, "mobile"));
            }

            if (errors.Count > 0)
            {
                return errors;
            }
        }

        var mobile = Mobile;
        Apply(input);
        if (Mobile != mobile)
        {
            // An acceptance was for the old number; whoever holds the new one is invited afresh.
            PendingPersonId = null;
        }

        return [];
    }

    /// <summary>Sets a company's phone and address (R-0027 FR-3); a person takes neither.</summary>
    public IReadOnlyList<DomainError> SetCompanyContact(string? phone, string? address)
    {
        var errors = new List<DomainError>();
        if (Kind == PartyKind.Real)
        {
            foreach (var (value, field) in new[] { (phone, "phone"), (address, "address") })
            {
                if (!string.IsNullOrWhiteSpace(value))
                {
                    errors.Add(new DomainError(PeopleErrors.NotApplicable, field));
                }
            }

            return errors;
        }

        var normalized = string.IsNullOrWhiteSpace(phone) ? null : AccountRules.NormalizePhone(phone);
        if (normalized is null && !string.IsNullOrWhiteSpace(phone))
        {
            errors.Add(new DomainError(TextRules.InvalidFormat, "phone"));
        }

        var trimmed = TextRules.OptionalText(address, AddressMaxLength, "address", errors);
        if (errors.Count == 0)
        {
            Phone = normalized;
            Address = trimmed;
        }

        return errors;
    }

    /// <summary>Records an acceptance that waits for the manager, because the verified name differs from the
    /// recorded one (ADR 0021 point 4).</summary>
    public void AwaitConfirmation(long personId) => PendingPersonId = personId;

    /// <summary>Drops an acceptance waiting for the manager (a merge left it pointing at a person merged away).</summary>
    public void ClearPending() => PendingPersonId = null;

    /// <summary>Links the record to a verified person, copying their name and mobile (ADR 0021 point 4). A person whose
    /// number moved has no verified mobile; the record then keeps its own copy.</summary>
    public void Link(long personId, string firstName, string lastName, string? mobile)
    {
        PersonId = personId;
        PendingPersonId = null;
        Kind = PartyKind.Real;
        FirstName = firstName;
        LastName = lastName;
        LegalName = null;
        DisplayName = $"{firstName} {lastName}";
        SearchName = PersianText.SearchKey(DisplayName);
        Mobile = mobile ?? Mobile;
    }

    /// <summary>Ends the link; the record keeps the last copy of the name (ADR 0021 point 5).</summary>
    public void Unlink() => PersonId = null;

    /// <summary>"This number no longer belongs to this person" (ADR 0021 point 6): ends the link and any acceptance
    /// waiting for confirmation, and records <paramref name="newMobile"/>, which may be empty. The record keeps its
    /// name, history and tenures, and becomes an invitation for the new number.</summary>
    public IReadOnlyList<DomainError> ReleaseNumber(string? newMobile)
    {
        string? mobile = null;
        if (!string.IsNullOrWhiteSpace(newMobile))
        {
            mobile = AccountRules.NormalizePhone(newMobile);
            if (mobile is null)
            {
                return [new DomainError(TextRules.InvalidFormat, "newMobile")];
            }

            if (mobile == Mobile)
            {
                return [new DomainError(PartyErrors.SameMobile, "newMobile")];
            }
        }

        if (Kind != PartyKind.Real)
        {
            return [new DomainError(PeopleErrors.NotApplicable, "newMobile")];
        }

        PersonId = null;
        PendingPersonId = null;
        Mobile = mobile;
        return [];
    }

    private List<DomainError> Apply(PartyInput input)
    {
        var errors = new List<DomainError>();
        Kind = input.Kind;
        if (input.Kind == PartyKind.Real)
        {
            FirstName = TextRules.RequiredText(input.FirstName, NameMaxLength, "firstName", errors);
            LastName = TextRules.RequiredText(input.LastName, NameMaxLength, "lastName", errors);
            if (!string.IsNullOrWhiteSpace(input.LegalName))
            {
                errors.Add(new DomainError(PeopleErrors.NotApplicable, "legalName"));
            }

            LegalName = null;
            DisplayName = $"{FirstName} {LastName}";
            Phone = null;
            Address = null;
        }
        else
        {
            LegalName = TextRules.RequiredText(input.LegalName, LegalNameMaxLength, "legalName", errors);
            foreach (var (value, field) in new[] { (input.FirstName, "firstName"), (input.LastName, "lastName") })
            {
                if (!string.IsNullOrWhiteSpace(value))
                {
                    errors.Add(new DomainError(PeopleErrors.NotApplicable, field));
                }
            }

            FirstName = null;
            LastName = null;
            DisplayName = LegalName;
        }

        SearchName = PersianText.SearchKey(DisplayName);

        Mobile = null;
        if (!string.IsNullOrWhiteSpace(input.Mobile))
        {
            Mobile = AccountRules.NormalizePhone(input.Mobile);
            if (Mobile is null)
            {
                errors.Add(new DomainError(TextRules.InvalidFormat, "mobile"));
            }
        }

        NationalCode = null;
        if (!string.IsNullOrWhiteSpace(input.NationalCode))
        {
            NationalCode = input.Kind == PartyKind.Real
                ? NationalNumbers.NormalizeNationalCode(input.NationalCode)
                : NationalNumbers.NormalizeLegalId(input.NationalCode);
            if (NationalCode is null)
            {
                errors.Add(new DomainError(TextRules.InvalidFormat, "nationalCode"));
            }
        }

        Email = string.IsNullOrWhiteSpace(input.Email) ? null : input.Email.Trim();
        if (Email is not null && (Email.Length > AccountRules.EmailMaxLength || !AccountRules.IsPlausibleEmail(Email)))
        {
            errors.Add(new DomainError(TextRules.InvalidFormat, "email"));
        }

        return errors;
    }
}

public static class PartyErrors
{
    /// <summary>The record is linked to a verified person, whose name only they change (R-0023 AC-7).</summary>
    public const string NameChangeNotAllowed = "parties.name_change_not_allowed";

    /// <summary>The record is linked to a verified person: its kind and mobile cannot change (ADR 0021 point 5).</summary>
    public const string LinkedChangeNotAllowed = "parties.linked_change_not_allowed";

    /// <summary>The manager reached the day's limit of mobile lookups (R-0023 AC-5).</summary>
    public const string LookupLimit = "tenancy.lookup_limit";

    /// <summary>The new number is the one the record already has.</summary>
    public const string SameMobile = "parties.same_mobile";

    /// <summary>Two records cannot be merged: the same record, different kinds, or linked to different persons.</summary>
    public const string MergeNotAllowed = "parties.merge_not_allowed";
}
