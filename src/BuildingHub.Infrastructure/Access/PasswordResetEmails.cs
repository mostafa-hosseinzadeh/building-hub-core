using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Common;
using BuildingHub.Infrastructure.Email;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace BuildingHub.Infrastructure.Access;

/// <summary>
/// Password reset by email (R-0003 FR-5, ADR 0013). The link carries the user id and an Identity reset token in the
/// fragment, which browsers never send to a server, so it stays out of logs. The token is tied to the account's
/// security stamp, so it works once and lapses after 24 hours (Identity's default token lifetime). Available only when
/// email is configured and <c>App:PublicBaseUrl</c> gives the address for the link; the request's own host is never
/// used, since a forged Host header would send the token elsewhere.
/// </summary>
public sealed class PasswordResetEmails(
    UserManager<UserAccount> users,
    EmailOutbox queue,
    IOptions<EmailOptions> email,
    IConfiguration configuration,
    AuditLog audit,
    IAppDb db)
{
    public const string ResetPath = "/reset-password";

    public bool IsAvailable => email.Value.IsConfigured && PublicUrl is not null;

    private Uri? PublicUrl =>
        Uri.TryCreate(configuration["App:PublicBaseUrl"], UriKind.Absolute, out var url) && (url.Scheme == Uri.UriSchemeHttps || url.Scheme == Uri.UriSchemeHttp)
            ? url
            : null;

    /// <summary>Queues a reset link for the account of <paramref name="login"/> when it has an email address. The caller
    /// answers the same way whatever happens, so the answer does not reveal which logins exist.</summary>
    public async Task<Result<bool>> RequestAsync(string? login, CancellationToken cancellationToken)
    {
        if (!IsAvailable)
        {
            return new DomainError(AccessErrors.EmailResetUnavailable);
        }

        var user = await UserAccountService.FindUserByLoginAsync(users, login, cancellationToken);
        if (user?.Email is null)
        {
            return true;
        }

        var token = await users.GeneratePasswordResetTokenAsync(user);
        var link = new Uri(PublicUrl!, $"{ResetPath}#user={user.Id}&token={Uri.EscapeDataString(token)}");
        var persian = user.PreferredLanguage != UiLanguage.En;
        var queued = queue.TryEnqueue(new EmailMessage(
            user.Email,
            EmailText.Get("PasswordResetSubject", persian),
            string.Format(System.Globalization.CultureInfo.InvariantCulture, EmailText.Get("PasswordResetBody", persian), user.DisplayName, link)));
        audit.Record("access.reset_email_requested", nameof(UserAccount), user.Id, new { Queued = queued }, user.Id);
        await db.SaveAsync(cancellationToken);
        return true;
    }

    /// <summary>Sets a new password with the token from the link. Unlocks the account and ends its other sessions.</summary>
    public async Task<Result<bool>> ResetAsync(long userId, string? token, string? password, CancellationToken cancellationToken)
    {
        var errors = new List<DomainError>();
        UserAccountService.ValidatePassword(password, "newPassword", errors);
        if (errors.Count > 0)
        {
            return Result.Failure<bool>(errors);
        }

        var user = await users.FindByIdAsync(userId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (user is null || user.MergedIntoId is not null || string.IsNullOrEmpty(token)
            || !await users.VerifyUserTokenAsync(user, users.Options.Tokens.PasswordResetTokenProvider, UserManager<UserAccount>.ResetPasswordTokenPurpose, token))
        {
            audit.Record("access.reset_link_failed", nameof(UserAccount), user?.Id, null, user?.Id);
            await db.SaveAsync(cancellationToken);
            return new DomainError(AccessErrors.ResetLinkInvalid);
        }

        user.PasswordHash = users.PasswordHasher.HashPassword(user, password!);
        user.AccessFailedCount = 0;
        user.LockoutEnd = null;
        user.LastFailedLoginAt = null;
        audit.Record("access.password_reset_by_email", nameof(UserAccount), user.Id, null, user.Id);
        // A new stamp makes the token used and ends other sessions; it also saves the changes above and the event.
        var result = await users.UpdateSecurityStampAsync(user);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException("Identity refused the change: " + string.Join(", ", result.Errors.Select(e => e.Code)));
        }

        return true;
    }
}
