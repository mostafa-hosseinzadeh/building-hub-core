using System.Text;

namespace BuildingHub.Domain.Identity;

/// <summary>Compares the name a building recorded with the name a person verified (ADR 0021 point 4, fault 3).</summary>
public static class PersonNames
{
    /// <summary>True when both names are the same after Persian letter normalisation: Arabic yeh and kaf (ي, ى, ك)
    /// read as Persian yeh and keheh (ی, ک), and spaces, half-spaces (zero-width non-joiner) and other zero-width
    /// marks are ignored, as is the case of Latin letters.</summary>
    public static bool Same(string? firstA, string? lastA, string? firstB, string? lastB) =>
        Normalize(firstA + lastA) == Normalize(firstB + lastB);

    public static string Normalize(string? name)
    {
        var builder = new StringBuilder(name?.Length ?? 0);
        foreach (var c in name ?? "")
        {
            switch (c)
            {
                case 'ي' or 'ى':
                    builder.Append('ی');
                    break;
                case 'ك':
                    builder.Append('ک');
                    break;
                case '‌' or '‍' or '​' or '‎' or '‏' or '﻿':
                    break;
                default:
                    if (!char.IsWhiteSpace(c))
                    {
                        builder.Append(char.ToLowerInvariant(c));
                    }

                    break;
            }
        }

        return builder.ToString();
    }
}
