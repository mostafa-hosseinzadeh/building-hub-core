using BuildingHub.Contracts.Building;

namespace BuildingHub.Web.Client.Features.Access;

/// <summary>The fields of a new account with a password, while the setup wizard collects them.</summary>
public sealed class AccountDraft
{
    public string? DisplayName { get; set; }

    public string? Phone { get; set; }

    public string? UserName { get; set; }

    public string? Email { get; set; }

    public string? Password { get; set; }

    /// <summary>The required fields are filled; the server checks the rest.</summary>
    public bool IsComplete =>
        !string.IsNullOrWhiteSpace(DisplayName) && !string.IsNullOrWhiteSpace(Phone) && !string.IsNullOrEmpty(Password);

    public NewAccount ToAccount() => new(Blank(UserName), DisplayName!.Trim(), Phone!.Trim(), Blank(Email), Password!);

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
