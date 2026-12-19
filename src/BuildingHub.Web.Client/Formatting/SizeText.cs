using System.Globalization;

namespace BuildingHub.Web.Client.Formatting;

/// <summary>A storage size in bytes as people read it: <c>0 B</c>, <c>740 KB</c>, <c>1.5 MB</c>, <c>2 GB</c>, in
/// steps of 1024 and Western digits (ADR 0019).</summary>
public static class SizeText
{
    private static readonly string[] Units = ["B", "KB", "MB", "GB", "TB"];

    public static string Format(long bytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bytes);
        var value = (double)bytes;
        var unit = 0;
        while (value >= 1024 && unit < Units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return (unit == 0 ? bytes.ToString(CultureInfo.InvariantCulture) : value.ToString("0.#", CultureInfo.InvariantCulture)) + " " + Units[unit];
    }
}
