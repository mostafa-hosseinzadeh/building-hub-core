using System.Reflection;
using BuildingHub.Domain.Access;
using Microsoft.AspNetCore.Identity;

namespace BuildingHub.Infrastructure.Access;

/// <summary>Refuses passwords on the bundled list of common passwords, ignoring case (see README.md here).</summary>
public sealed class CommonPasswordValidator : IPasswordValidator<UserAccount>
{
    private static readonly Lazy<HashSet<string>> Common = new(Load);

    public Task<IdentityResult> ValidateAsync(UserManager<UserAccount> manager, UserAccount user, string? password) =>
        Task.FromResult(password is not null && IsCommon(password)
            ? IdentityResult.Failed(new IdentityError { Code = AccessErrors.PasswordTooCommon, Description = "The password is too common." })
            : IdentityResult.Success);

    public static bool IsCommon(string password) => Common.Value.Contains(password);

    private static HashSet<string> Load()
    {
        using var stream = Assembly.GetExecutingAssembly()
            .GetManifestResourceStream("BuildingHub.Infrastructure.Access.common-passwords.txt")
            ?? throw new InvalidOperationException("The common password list is missing from the assembly.");
        using var reader = new StreamReader(stream);
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (reader.ReadLine() is { } line)
        {
            if (line.Length > 0)
            {
                set.Add(line);
            }
        }

        return set;
    }
}
