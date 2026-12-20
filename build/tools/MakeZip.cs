// Packs a folder into a zip with forward-slash entry names, for the Windows package (release.sh, R-0022 FR-1).
// Usage: dotnet run build/tools/MakeZip.cs -- <folder> <zip>
using System.IO.Compression;

if (args.Length != 2 || !Directory.Exists(args[0]))
{
    Console.Error.WriteLine("Usage: dotnet run build/tools/MakeZip.cs -- <folder> <zip>");
    return 2;
}

var folder = Path.GetFullPath(args[0]);
var zip = Path.GetFullPath(args[1]);
File.Delete(zip);
using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
{
    foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
    {
        var name = Path.GetRelativePath(folder, file).Replace('\\', '/');
        archive.CreateEntryFromFile(file, name, CompressionLevel.Optimal);
    }
}

Console.WriteLine($"{zip}: {new FileInfo(zip).Length / 1024 / 1024} MB");
return 0;
