using BuildingHub.Application.Audit;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Building;
using BuildingHub.Contracts.Errors;
using BuildingHub.Domain.Buildings;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.People;
using Microsoft.EntityFrameworkCore;
using ApartmentMeasure = BuildingHub.Domain.Buildings.ApartmentMeasure;

namespace BuildingHub.Application.Buildings;

/// <summary>The blocks of a building (R-0028 FR-1 to FR-3, ADR 0023). A building starts with one, which no answer
/// mentions; dividing it names that one and adds the second. Every change answers with the blocks that are left to
/// show.</summary>
public sealed class Blocks(IAppDb db, AuditLog audit, Ledger.ILedgerLocks locks, TimeProvider clock)
{
    private const string NameIndex = "IX_Block_Name";

    /// <summary>The blocks in order with their apartments; empty while the building has one block (FR-2).</summary>
    public async Task<IReadOnlyList<BlockItem>> ListAsync(CancellationToken cancellationToken)
    {
        var blocks = await ShownBlocks.ListAsync(db, cancellationToken);
        if (blocks.Count == 0)
        {
            return [];
        }

        var today = (await db.Buildings.AsNoTracking().SingleAsync(cancellationToken)).DateOf(clock.GetUtcNow());
        var apartments = await db.Apartments.AsNoTracking()
            .Select(a => new
            {
                a.BlockId,
                Area = a.AttributeValues
                    .Where(v => v.Attribute == ApartmentMeasure.Area && v.EffectiveFrom <= today && (v.EffectiveTo == null || v.EffectiveTo >= today))
                    .Select(v => (decimal?)v.Value).FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);
        var byBlock = apartments.ToLookup(a => a.BlockId, a => a.Area ?? 0);
        return [.. blocks.Select(b => new BlockItem(b.Id, b.Name, byBlock[b.Id].Count(), byBlock[b.Id].Sum()))];
    }

    /// <summary>Adds the second block and names the first (FR-2). Earlier records stay records of the whole building
    /// (FR-8).</summary>
    public Task<Result<IReadOnlyList<BlockItem>>> DivideAsync(DivideBuildingRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return SaveAsync(
            async (blocks, token) =>
            {
                if (blocks.Count > 1)
                {
                    return [new DomainError(BuildingErrors.AlreadyDivided)];
                }

                var first = blocks[0];
                var second = Block.Create(input.SecondName, first.SortOrder + 1, "secondName");
                IReadOnlyList<DomainError> errors = [.. first.Rename(input.FirstName, "firstName"), .. second.Errors];
                if (errors.Count > 0)
                {
                    return errors;
                }

                if (second.Value.HasSameName(first))
                {
                    return [new DomainError(BuildingErrors.BlockNameTaken, "secondName")];
                }

                var ids = (input.SecondBlockApartmentIds ?? []).Distinct().ToList();
                var moved = await db.Apartments.Where(a => ids.Contains(a.Id)).ToListAsync(token);
                if (moved.Count != ids.Count)
                {
                    return [new DomainError(PeopleErrors.UnknownReference, "secondBlockApartmentIds")];
                }

                // A building that had blocks before may have charges of the one that was left.
                await locks.LockFiscalYearsAsync(token);
                if (await FixedBlocks.CheckAsync(db, ids, token) is { } isFixed)
                {
                    return [isFixed];
                }

                db.Blocks.Add(second.Value);
                await db.SaveAsync(token);
                foreach (var apartment in moved)
                {
                    apartment.MoveTo(second.Value.Id, apartment.Number);
                }

                audit.Record("building.divided", nameof(Block), second.Value.Id, new
                {
                    First = new { first.Id, first.Name },
                    Second = new { second.Value.Id, second.Value.Name },
                    SecondBlockApartmentIds = ids,
                });
                return [];
            },
            "secondName",
            cancellationToken);
    }

    public Task<Result<IReadOnlyList<BlockItem>>> AddAsync(SaveBlockRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return ChangeAsync(
            async (blocks, token) =>
            {
                var added = Block.Create(input.Name, blocks.Max(b => b.SortOrder) + 1);
                if (!added.IsSuccess)
                {
                    return added.Errors;
                }

                if (blocks.Exists(added.Value.HasSameName))
                {
                    return [new DomainError(BuildingErrors.BlockNameTaken, "name")];
                }

                db.Blocks.Add(added.Value);
                await db.SaveAsync(token);
                audit.Record("building.block_added", nameof(Block), added.Value.Id, new { added.Value.Name });
                return [];
            },
            cancellationToken);
    }

    /// <summary>Renames a block; its earlier records show the new name too.</summary>
    public Task<Result<IReadOnlyList<BlockItem>>> RenameAsync(long id, SaveBlockRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return ChangeAsync(
            (blocks, _) =>
            {
                if (blocks.Find(b => b.Id == id) is not { } block)
                {
                    return Errors(new DomainError(ErrorCodes.NotFound));
                }

                var before = block.Name;
                var errors = block.Rename(input.Name);
                if (errors.Count > 0)
                {
                    return Task.FromResult(errors);
                }

                if (blocks.Exists(b => b != block && b.HasSameName(block)))
                {
                    return Errors(new DomainError(BuildingErrors.BlockNameTaken, "name"));
                }

                audit.Record("building.block_renamed", nameof(Block), id, new { Before = before, After = block.Name });
                return Errors();
            },
            cancellationToken);
    }

    /// <summary>Puts the blocks in the order given, which names each block once.</summary>
    public Task<Result<IReadOnlyList<BlockItem>>> OrderAsync(OrderBlocksRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return ChangeAsync(
            (blocks, _) =>
            {
                var ids = input.BlockIds ?? [];
                if (!ids.Order().SequenceEqual(blocks.Select(b => b.Id).Order()))
                {
                    return Errors(new DomainError(PeopleErrors.UnknownReference, "blockIds"));
                }

                for (var i = 0; i < ids.Count; i++)
                {
                    blocks.Find(b => b.Id == ids[i])!.PlaceAt(i);
                }

                audit.Record("building.blocks_ordered", nameof(Block), null, new { BlockIds = ids });
                return Errors();
            },
            cancellationToken);
    }

    /// <summary>Removes a block without an apartment, a rule, a charge line or a journal line (FR-3). When one block is left, blocks are
    /// no longer shown.</summary>
    public async Task<Result<IReadOnlyList<BlockItem>>> RemoveAsync(long id, CancellationToken cancellationToken)
    {
        try
        {
            return await ChangeAsync(
                async (blocks, token) =>
                {
                    if (blocks.Find(b => b.Id == id) is not { } block)
                    {
                        return [new DomainError(ErrorCodes.NotFound)];
                    }

                    if (await db.Apartments.AnyAsync(a => a.BlockId == id, token)
                        || await db.Rules.AnyAsync(r => r.BlockId == id, token)
                        || await db.ChargeLines.AnyAsync(l => l.BlockId == id, token)
                        || await db.JournalLines.AnyAsync(l => l.BlockId == id, token))
                    {
                        return [new DomainError(BuildingErrors.BlockInUse)];
                    }

                    db.Blocks.Remove(block);
                    audit.Record("building.block_removed", nameof(Block), id, new { block.Name });
                    return [];
                },
                cancellationToken);
        }
        catch (DbUpdateException e) when (db.IsReferenceViolation(e))
        {
            // Something was recorded for the block at the same moment.
            return new DomainError(BuildingErrors.BlockInUse);
        }
    }

    /// <summary>A change of a building that is divided already.</summary>
    private Task<Result<IReadOnlyList<BlockItem>>> ChangeAsync(
        Func<List<Block>, CancellationToken, Task<IReadOnlyList<DomainError>>> change, CancellationToken cancellationToken) => SaveAsync(
        async (blocks, token) => blocks.Count > 1 ? await change(blocks, token) : [new DomainError(BuildingErrors.NotDivided)],
        "name",
        cancellationToken);

    private async Task<Result<IReadOnlyList<BlockItem>>> SaveAsync(
        Func<List<Block>, CancellationToken, Task<IReadOnlyList<DomainError>>> change, string nameField, CancellationToken cancellationToken)
    {
        try
        {
            return await db.InTransactionAsync(
                async token =>
                {
                    // Writing every row locks them until the commit, so changes of the blocks run one after another: two
                    // removals at once cannot leave a building without a block.
                    await db.Blocks.ExecuteUpdateAsync(s => s.SetProperty(b => b.SortOrder, b => b.SortOrder), token);
                    var blocks = await db.Blocks.OrderBy(b => b.SortOrder).ThenBy(b => b.Id).ToListAsync(token);
                    var errors = await change(blocks, token);
                    if (errors.Count > 0)
                    {
                        return Result.Failure<IReadOnlyList<BlockItem>>(errors);
                    }

                    await db.SaveAsync(token);
                    return Result.Success(await ListAsync(token));
                },
                cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new DomainError(ErrorCodes.Conflict);
        }
        catch (DbUpdateException e) when (db.IsUniqueViolation(e, NameIndex))
        {
            return new DomainError(BuildingErrors.BlockNameTaken, nameField);
        }
    }

    private static Task<IReadOnlyList<DomainError>> Errors(params DomainError[] errors) => Task.FromResult<IReadOnlyList<DomainError>>(errors);
}
