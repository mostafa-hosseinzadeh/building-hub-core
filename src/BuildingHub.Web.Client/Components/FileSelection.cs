using BuildingHub.Contracts.Files;

namespace BuildingHub.Web.Client.Components;

/// <summary>The files chosen in a form, uploaded and not yet taken by a record. A form that opens or was sent takes a
/// new selection, so an upload still running for the old one does not appear in it.</summary>
public sealed class FileSelection
{
    private readonly List<FileItem> _files = [];

    public IReadOnlyList<FileItem> Files => _files;

    /// <summary>True while an upload runs; the form waits for it before it is sent.</summary>
    public bool Uploading { get; set; }

    /// <summary>The ids for the request that saves the record; null when no file was chosen.</summary>
    public IReadOnlyList<long>? Ids => _files.Count == 0 ? null : [.. _files.Select(f => f.Id)];

    public void Add(FileItem file) => _files.Add(file);

    public void Remove(FileItem file) => _files.Remove(file);
}
