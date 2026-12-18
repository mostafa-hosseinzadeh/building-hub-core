namespace BuildingHub.Web.Client.Features.Access;

/// <summary>Reads the <c>token</c> of a one-time link's fragment (<c>#token=…</c>).</summary>
public static class LinkFragment
{
    public static string? Token(string? fragment)
    {
        foreach (var part in (fragment ?? "").TrimStart('#').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var pair = part.Split('=', 2);
            if (pair.Length == 2 && pair[0] == "token" && pair[1].Length > 0)
            {
                return Uri.UnescapeDataString(pair[1]);
            }
        }

        return null;
    }
}
