using System.Security.Cryptography;
using BuildingHub.Application.Common;
using BuildingHub.Contracts.Files;
using BuildingHub.Domain.Access;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Files;
using BuildingHub.Domain.People;
using BuildingHub.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace BuildingHub.Application.Files;

/// <summary>A file's content on its way to the user.</summary>
public sealed record FileContent(Stream Content, string Name, FileType Type);

/// <summary>
/// Uploaded files (R-0017). A user uploads a file first and then names it in the request that saves the record it
/// belongs to, which takes it with <see cref="LinkAsync"/> in the same transaction. Until then only the uploader sees
/// it, and <c>UnusedFilesCleanup</c> deletes it after a day. A linked file is read only by those who may read its
/// record (FR-4); anyone else gets the same 404 as for a file that does not exist (AC-3).
/// </summary>
public sealed class StoredFiles(IAppDb db, IFileStore store, IImageCleaner images, IRequestContext request, ITenantContext tenant, TimeProvider clock)
{
    /// <summary>Checks, cleans and stores an upload of the signed-in user.</summary>
    public async Task<Result<FileItem>> UploadAsync(byte[] content, string? name, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        var userId = request.UserId!.Value;
        if (content.Length > StoredFile.MaxSize)
        {
            return new DomainError(FileErrors.TooLarge);
        }

        if (FileTypes.Detect(content) is not { } type)
        {
            return new DomainError(FileErrors.TypeNotAllowed);
        }

        if (await db.StoredFiles.IgnoreQueryFilters().CountAsync(f => f.UploadedByUserId == userId && f.LinkedAt == null, cancellationToken) >= StoredFile.MaxUnusedPerUser)
        {
            return new DomainError(FileErrors.TooManyUnused);
        }

        if (type.IsImage())
        {
            var cleaned = await images.CleanAsync(content, type, cancellationToken);
            if (!cleaned.IsSuccess)
            {
                return Result.Failure<FileItem>(cleaned.Errors);
            }

            content = cleaned.Value;
        }

        var key = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(StoredFile.StorageKeyLength / 2));
        var file = StoredFile.Create(key, name, type, content.Length, Convert.ToHexString(SHA256.HashData(content)), userId, clock.GetUtcNow());

        // The content comes first, so that no record ever names content that was not stored.
        await store.SaveAsync(key, content, type.ContentType(), cancellationToken);
        try
        {
            db.StoredFiles.Add(file);
            await db.SaveAsync(cancellationToken);
        }
        catch
        {
            await store.DeleteAsync(key, CancellationToken.None);
            throw;
        }

        return Item(file);
    }

    /// <summary>
    /// Gives the user's uploads <paramref name="ids"/> to a record of the request's building, or to a central record
    /// outside a building, inside the caller's transaction. An id that is not an unused upload of this user is an
    /// unknown reference on <paramref name="field"/>; one over the building's limit is too large there (FR-1). It is checked
    /// here because an upload has no building yet, and on the stored size, which is what the building keeps. Two records that take one file at the same moment end in a
    /// concurrency conflict for the second.
    /// </summary>
    public async Task<Result<IReadOnlyList<StoredFile>>> LinkAsync(IReadOnlyCollection<long>? ids, string field, int most, bool imagesOnly, CancellationToken cancellationToken)
    {
        var wanted = (ids ?? []).Distinct().ToList();
        if (wanted.Count == 0)
        {
            return Result.Success<IReadOnlyList<StoredFile>>([]);
        }

        if (wanted.Count > most)
        {
            return new DomainError(FileErrors.TooMany, field);
        }

        var userId = request.UserId!.Value;
        var files = await db.StoredFiles.IgnoreQueryFilters()
            .Where(f => wanted.Contains(f.Id) && f.UploadedByUserId == userId && f.LinkedAt == null)
            .OrderBy(f => f.Id)
            .ToListAsync(cancellationToken);
        if (files.Count != wanted.Count)
        {
            return new DomainError(PeopleErrors.UnknownReference, field);
        }

        if (imagesOnly && files.Any(f => !f.Type.IsImage()))
        {
            return new DomainError(FileErrors.TypeNotAllowed, field);
        }

        var maxSize = await MaxSizeAsync(tenant.TenantId, cancellationToken);
        if (files.Any(f => f.Size > maxSize))
        {
            return new DomainError(FileErrors.TooLarge, field);
        }

        var now = clock.GetUtcNow();
        files.ForEach(f => f.Link(tenant.TenantId, now));
        return Result.Success<IReadOnlyList<StoredFile>>(files);
    }

    /// <summary>The largest stored file of the building's records, in bytes; of central records when null (FR-1).</summary>
    public async Task<long> MaxSizeAsync(long? tenantId, CancellationToken cancellationToken) => Tenant.MaxFileSizeOf(
        tenantId is { } id
            ? await db.Tenants.AsNoTracking().Where(t => t.Id == id).Select(t => t.MaxFileKilobytes).SingleOrDefaultAsync(cancellationToken)
            : null);

    /// <summary>The files <paramref name="ids"/> by id, for records the caller may read already.</summary>
    public async Task<IReadOnlyDictionary<long, FileItem>> ItemsAsync(IEnumerable<long?> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.OfType<long>().Distinct().ToList();
        return wanted.Count == 0
            ? new Dictionary<long, FileItem>()
            : (await db.StoredFiles.IgnoreQueryFilters().AsNoTracking().Where(f => wanted.Contains(f.Id)).ToListAsync(cancellationToken)).ToDictionary(f => f.Id, Item);
    }

    /// <summary>A file of a record of the request's building, for those who read that record: tickets and subscription
    /// claims are the manager's and the administrator's; decisions, expenses and other income also the auditor's (R-0006 FR-1, R-0012).</summary>
    public async Task<Result<FileContent>> OpenInBuildingAsync(long id, CancellationToken cancellationToken)
    {
        var file = await db.StoredFiles.AsNoTracking().SingleOrDefaultAsync(f => f.Id == id && f.LinkedAt != null, cancellationToken);
        var manages = request.Roles.Contains(Role.Manager) || request.Roles.Contains(Role.Administrator);
        var allowed = file is not null
            && ((manages
                    && (await db.TicketAttachments.AnyAsync(a => a.FileId == id, cancellationToken)
                        || await db.SubscriptionClaims.AnyAsync(c => c.ReceiptFileId == id, cancellationToken)))
                || ((manages || request.Roles.Contains(Role.Auditor))
                    && (await db.DecisionFiles.AnyAsync(d => d.FileId == id, cancellationToken)
                        || await db.ExpenseFiles.AnyAsync(f => f.FileId == id, cancellationToken)
                        || await db.OtherIncomeFiles.AnyAsync(f => f.FileId == id, cancellationToken))));
        return await OpenAsync(file, allowed, cancellationToken);
    }

    /// <summary>A file outside any building: the user's own unused upload, the screenshot of their own feedback, and
    /// for the administrator the files of every feedback, ticket and subscription claim.</summary>
    public async Task<Result<FileContent>> OpenAsync(long id, CancellationToken cancellationToken)
    {
        var userId = request.UserId!.Value;
        var file = await db.StoredFiles.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(f => f.Id == id, cancellationToken);
        var allowed = file is not null && (file.LinkedAt is null
            ? file.UploadedByUserId == userId
            : request.Roles.Contains(Role.Administrator)
                ? await db.Feedback.AnyAsync(f => f.ScreenshotFileId == id, cancellationToken)
                    || await db.TicketAttachments.IgnoreQueryFilters().AnyAsync(a => a.FileId == id, cancellationToken)
                    || await db.SubscriptionClaims.IgnoreQueryFilters().AnyAsync(c => c.ReceiptFileId == id, cancellationToken)
                : await db.Feedback.AnyAsync(f => f.ScreenshotFileId == id && f.UserId == userId, cancellationToken));
        return await OpenAsync(file, allowed, cancellationToken);
    }

    public static FileItem Item(StoredFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return new FileItem(file.Id, file.OriginalName, file.Type.ContentType(), file.Size);
    }

    private async Task<Result<FileContent>> OpenAsync(StoredFile? file, bool allowed, CancellationToken cancellationToken) =>
        file is null || !allowed
            ? new DomainError(Contracts.Errors.ErrorCodes.NotFound)
            : new FileContent(await store.OpenAsync(file.StorageKey, cancellationToken), file.OriginalName, file.Type);
}
