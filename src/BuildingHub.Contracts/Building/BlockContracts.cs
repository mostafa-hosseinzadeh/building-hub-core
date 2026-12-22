namespace BuildingHub.Contracts.Building;

/// <summary>A block as other records name it (R-0028). It is null for the whole building, and always null while the
/// building has one block.</summary>
public sealed record BlockReference(long Id, string Name);

/// <summary>A block on the manager's page. <c>ApartmentCount</c> and <c>TotalArea</c> (today's values) include inactive
/// apartments.</summary>
public sealed record BlockItem(long Id, string Name, int ApartmentCount, decimal TotalArea);

/// <summary>Adds the second block and names the first (R-0028 FR-2). The apartments in <c>SecondBlockApartmentIds</c>
/// go to the second block; the others stay in the first.</summary>
public sealed record DivideBuildingRequest(string FirstName, string SecondName, IReadOnlyList<long>? SecondBlockApartmentIds = null);

/// <summary>A block's name when it is added or renamed.</summary>
public sealed record SaveBlockRequest(string Name);

/// <summary>Every block of the building, in the wanted order.</summary>
public sealed record OrderBlocksRequest(IReadOnlyList<long> BlockIds);

/// <summary>How an apartment is written: with the block's name before its number when the building has several blocks
/// (R-0028 FR-4), such as "A-1".</summary>
public static class ApartmentLabel
{
    public static string Of(string? blockName, string number) => blockName is null ? number : $"{blockName}-{number}";
}
