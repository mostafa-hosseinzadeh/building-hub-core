using BuildingHub.Application.Common;
using BuildingHub.Contracts.Building;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Application.Buildings;

/// <summary>The building's blocks as answers name them: none while it has one block, so nothing built from an answer can
/// mention blocks (R-0028 FR-2).</summary>
internal sealed class ShownBlocks
{
    private readonly Dictionary<long, BlockReference> _byId;

    private ShownBlocks(IEnumerable<BlockReference> blocks) => _byId = blocks.ToDictionary(b => b.Id);

    /// <summary>The blocks in the manager's order; empty while there is one.</summary>
    public static async Task<IReadOnlyList<BlockReference>> ListAsync(IAppDb db, CancellationToken cancellationToken)
    {
        var blocks = await db.Blocks.AsNoTracking()
            .OrderBy(b => b.SortOrder).ThenBy(b => b.Id)
            .Select(b => new BlockReference(b.Id, b.Name ?? ""))
            .ToListAsync(cancellationToken);
        return blocks.Count > 1 ? blocks : [];
    }

    public static async Task<ShownBlocks> ByIdAsync(IAppDb db, CancellationToken cancellationToken) => new(await ListAsync(db, cancellationToken));

    /// <summary>The block with <paramref name="id"/>, or null for the whole building and while there is one block.</summary>
    public BlockReference? Find(long? id) => id is { } known ? _byId.GetValueOrDefault(known) : null;
}
