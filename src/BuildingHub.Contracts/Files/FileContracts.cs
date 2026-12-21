namespace BuildingHub.Contracts.Files;

/// <summary>A stored file as its record shows it (R-0017). Its content is at <c>files/{id}</c>, or for a building's
/// record at <c>buildings/{route}/files/{id}</c>. <c>Size</c> is in bytes.</summary>
public sealed record FileItem(long Id, string Name, string ContentType, long Size);
