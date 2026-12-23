namespace BuildingHub.Domain.Common;

/// <summary>Reads the embedded CSV files a new building starts with. Their values never contain a comma.</summary>
internal static class SeedFile
{
    /// <summary>The rows of <paramref name="file"/>, named by folder and file, without its <paramref name="header"/>.</summary>
    public static List<string[]> Rows(string file, string header)
    {
        var resource = $"BuildingHub.Domain.{file}";
        using var stream = typeof(SeedFile).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"Embedded resource {resource} is missing.");
        using var reader = new StreamReader(stream);
        var lines = reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var columns = header.Split(',').Length;
        var rows = lines.Skip(1).Select(l => l.Split(',')).ToList();
        return lines[0] == header && rows.TrueForAll(r => r.Length == columns)
            ? rows
            : throw new FormatException($"{file} is malformed.");
    }
}
