using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Tenancy;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Identity;
using BuildingHub.Domain.People;
using Microsoft.EntityFrameworkCore;
using DomainMethod = BuildingHub.Domain.Identity.VerificationMethod;

namespace BuildingHub.Application.Access;

/// <summary>
/// The administrator's manual verification of a mobile (ADR 0021 point 2, fault 9; R-0023 FR-11): the fallback when the
/// platform bot cannot be used, after the administrator checked outside the system that the person holds the number,
/// for example in person or by calling it. It creates the verified person and gives them an account: the one named,
/// the unverified account that already has the number (the first administrator, accounts from M1), or a new account
/// without a password, which the administrator's reset code then opens (owner's decision at the start of step T.3a).
/// Audited in the platform's chain with the number masked and the administrator's reason.
/// </summary>
public sealed class ManualVerification(IAppDb db, IUserAccounts users, AuditLog audit, TimeProvider clock)
{
    public const int ReasonMaxLength = 500;

    /// <summary>The unique index on a verified person's mobile, hit when two verifications of one number race.</summary>
    public const string MobileIndex = "IX_Person_Mobile";

    public async Task<Result<VerifiedPersonResponse>> VerifyAsync(ManualVerificationRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var errors = new List<DomainError>();
        var check = VerifiedPerson.Create(input.Mobile, input.FirstName, input.LastName, clock.GetUtcNow(), DomainMethod.Manual);
        if (!check.IsSuccess)
        {
            errors.AddRange(check.Errors);
        }

        var reason = TextRules.RequiredText(input.Reason, ReasonMaxLength, "reason", errors);
        if (errors.Count > 0)
        {
            return Result.Failure<VerifiedPersonResponse>(errors);
        }

        var mobile = check.Value.Mobile;
        if (await db.VerifiedPersons.AnyAsync(p => p.Mobile == mobile, cancellationToken))
        {
            return new DomainError(IdentityErrors.MobileAlreadyVerified);
        }

        var account = input.UserId is { } named ? await users.FindAsync(named, cancellationToken) : await users.FindByLoginAsync(mobile, cancellationToken);
        if (input.UserId is not null && account is null)
        {
            return new DomainError(PeopleErrors.UnknownReference, "userId");
        }

        // A login lookup also finds user names; only an account holding this very number is taken.
        if (input.UserId is null && account?.Phone != mobile)
        {
            account = null;
        }

        if (account is not null && await db.VerifiedPersons.AnyAsync(p => p.UserAccountId == account.Id, cancellationToken))
        {
            return new DomainError(IdentityErrors.AccountAlreadyVerified);
        }

        try
        {
            return await db.InTransactionAsync<VerifiedPersonResponse>(
                async token =>
                {
                    var person = VerifiedPerson.Create(input.Mobile, input.FirstName, input.LastName, clock.GetUtcNow(), DomainMethod.Manual).Value;
                    long accountId;
                    IReadOnlyList<DomainError> refused;
                    if (account is not null)
                    {
                        accountId = account.Id;
                        refused = (await users.MarkVerifiedAsync(account.Id, mobile, person.DisplayName, token)).Errors;
                    }
                    else
                    {
                        var created = await users.CreateVerifiedAsync(person.DisplayName, mobile, token);
                        accountId = created.IsSuccess ? created.Value : 0;
                        refused = created.Errors;
                    }

                    if (refused.Count > 0)
                    {
                        return Result.Failure<VerifiedPersonResponse>([.. refused.Select(e => e.Field == "phone" ? e with { Field = "mobile" } : e)]);
                    }

                    person.AttachAccount(accountId);
                    db.VerifiedPersons.Add(person);
                    await db.SaveAsync(token);
                    audit.Record("identity.verified_manually", "Person", person.Id, new
                    {
                        UserId = accountId,
                        Mobile = AccountRules.MaskPhone(mobile),
                        NewAccount = account is null,
                        Reason = reason,
                    });
                    await db.SaveAsync(token);
                    return new VerifiedPersonResponse(
                        person.Id,
                        person.Mobile,
                        person.FirstName,
                        person.LastName,
                        accountId,
                        Contracts.Tenancy.VerificationMethod.Manual,
                        person.VerifiedAt);
                },
                cancellationToken);
        }
        catch (DbUpdateException e) when (db.IsUniqueViolation(e, MobileIndex))
        {
            return new DomainError(IdentityErrors.MobileAlreadyVerified);
        }
    }
}
