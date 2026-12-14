using BuildingHub.Web.Client.Api;
using BuildingHub.Web.Client.Resources;
using Microsoft.Extensions.Localization;

namespace BuildingHub.Web.Client.Formatting;

/// <summary>
/// The text for a problem the server or the network gave (FE-14). Each stable code has a text under
/// <c>Error.&lt;code&gt;</c>; a code without one shows the generic text with the correlation ID, so support can find the
/// request in the logs. Field errors use <c>Field.&lt;code&gt;</c>.
/// </summary>
public static class ProblemText
{
    public static string For(ApiProblem problem, IStringLocalizer<Strings> text)
    {
        ArgumentNullException.ThrowIfNull(problem);
        ArgumentNullException.ThrowIfNull(text);
        var known = text["Error." + problem.Code];
        if (!known.ResourceNotFound)
        {
            return known.Value;
        }

        return problem.CorrelationId is { } id ? text["Error.UnexpectedWithId", id].Value : text["Error.Unexpected"].Value;
    }

    /// <summary>The text for the field error on <paramref name="field"/>, or null when the field has none.</summary>
    public static string? ForField(ApiProblem? problem, string field, IStringLocalizer<Strings> text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (problem?.FieldCode(field) is not { } code)
        {
            return null;
        }

        var known = text["Field." + code];
        return known.ResourceNotFound ? text["Field.invalid"].Value : known.Value;
    }

    /// <summary>"Required." under an empty field, once the user has tried to submit (FE-16); otherwise null.</summary>
    public static string? Required(bool tried, string? value, IStringLocalizer<Strings> text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return tried && string.IsNullOrWhiteSpace(value) ? text["Field.validation.required"].Value : null;
    }

    /// <summary>"Required." under an empty field without text, such as a date or a choice.</summary>
    public static string? Required<T>(bool tried, T? value, IStringLocalizer<Strings> text)
        where T : struct
    {
        ArgumentNullException.ThrowIfNull(text);
        return tried && value is null ? text["Field.validation.required"].Value : null;
    }

    /// <summary>Whether the problem is only field errors, shown next to their fields rather than above the form.</summary>
    public static bool IsFieldsOnly(ApiProblem? problem) => problem is { Status: 400, Errors.Count: > 0 };
}
