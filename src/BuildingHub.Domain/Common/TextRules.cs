namespace BuildingHub.Domain.Common;

/// <summary>Checks shared by entities for free-text fields.</summary>
public static class TextRules
{
    public const string Required = "validation.required";
    public const string TooLong = "validation.too_long";
    public const string InvalidFormat = "validation.invalid_format";

    /// <summary>Trims <paramref name="value"/> and adds an error when it is missing or longer than <paramref name="maxLength"/>.</summary>
    public static string RequiredText(string? value, int maxLength, string field, List<DomainError> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        var trimmed = value?.Trim() ?? "";
        if (trimmed.Length == 0)
        {
            errors.Add(new DomainError(Required, field));
        }
        else if (trimmed.Length > maxLength)
        {
            errors.Add(new DomainError(TooLong, field));
        }

        return trimmed;
    }

    /// <summary>Trims <paramref name="value"/> to null when empty and adds an error when it is too long.</summary>
    public static string? OptionalText(string? value, int maxLength, string field, List<DomainError> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        if (trimmed.Length > maxLength)
        {
            errors.Add(new DomainError(TooLong, field));
        }

        return trimmed;
    }
}
