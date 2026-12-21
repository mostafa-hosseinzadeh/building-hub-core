using BuildingHub.Api.Access;
using BuildingHub.Application.Files;
using BuildingHub.Contracts.Errors;
using BuildingHub.Contracts.Files;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Files;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Net.Http.Headers;

namespace BuildingHub.Api.Endpoints;

/// <summary>Uploads and downloads (R-0017). An upload belongs to no building until a record takes it, so it is outside
/// any building; a building's files are read under its route, like its other data (ADR 0020).</summary>
internal static class FileEndpoints
{
    /// <summary>The whole request, a little over the file itself; the server's own limit is the same.</summary>
    private const long MaxRequestSize = 6 * 1024 * 1024;

    public static RouteGroupBuilder MapFileEndpoints(this RouteGroupBuilder api)
    {
        var files = api.MapGroup("/files").WithTags("Files");

        // The form is read here and not bound as IFormFile: binding would hand the antiforgery check to the
        // framework's middleware, and this API checks the X-CSRF header itself (AntiforgeryMiddleware).
        files.MapPost("/", async (HttpRequest request, StoredFiles service, CancellationToken cancellationToken) =>
            {
                var upload = await ReadAsync(request, cancellationToken);
                return upload.IsSuccess
                    ? Problems.From(await service.UploadAsync(upload.Value.Content, upload.Value.Name, cancellationToken))
                    : Problems.From(upload.Errors);
            })
            .RequirePolicy(Policies.Authenticated)
            .WithName("UploadFile")
            .Accepts<IFormFile>("multipart/form-data")
            .Produces<FileItem>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge)
            .ProducesProblem(StatusCodes.Status415UnsupportedMediaType);

        files.MapGet("/{id:long}", async (long id, HttpContext context, StoredFiles service, CancellationToken cancellationToken) =>
                Send(context, await service.OpenAsync(id, cancellationToken)))
            .RequirePolicy(Policies.Authenticated)
            .WithName("GetFile")
            .Produces(StatusCodes.Status200OK, contentType: "application/octet-stream")
            .ProducesProblem(StatusCodes.Status404NotFound);
        return files;
    }

    /// <summary>The files of the building's records. Every role may ask; the record decides (FR-4, AC-3).</summary>
    public static RouteGroupBuilder MapBuildingFileEndpoints(this RouteGroupBuilder building)
    {
        var files = building.MapGroup("/files").WithTags("Files");
        files.MapGet("/{id:long}", async (long id, HttpContext context, StoredFiles service, CancellationToken cancellationToken) =>
                Send(context, await service.OpenInBuildingAsync(id, cancellationToken)))
            .RequirePolicy(Policies.ScopedRead)
            .WithName("GetBuildingFile")
            .Produces(StatusCodes.Status200OK, contentType: "application/octet-stream")
            .ProducesProblem(StatusCodes.Status404NotFound);
        return files;
    }

    private static async Task<Result<(byte[] Content, string? Name)>> ReadAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (!request.HasFormContentType)
        {
            return new DomainError(ErrorCodes.UnsupportedMediaType);
        }

        try
        {
            // Kept in memory, which the request limit bounds: nothing of an upload reaches a temporary folder, and an
            // IOException below can only come from the request.
            var options = new FormOptions { MultipartBodyLengthLimit = MaxRequestSize, MemoryBufferThreshold = (int)MaxRequestSize, ValueCountLimit = 8 };
            var form = await request.ReadFormAsync(options, cancellationToken);
            if (form.Files.GetFile("file") is not { Length: > 0 } file)
            {
                return new DomainError(TextRules.Required, "file");
            }

            if (file.Length > StoredFile.MaxSize)
            {
                return new DomainError(FileErrors.TooLarge);
            }

            var content = new byte[file.Length];
            await using var stream = file.OpenReadStream();
            await stream.ReadExactlyAsync(content, cancellationToken);
            return (content, file.FileName);
        }
        catch (BadHttpRequestException e) when (e.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return new DomainError(FileErrors.TooLarge);
        }
        catch (Exception e) when (e is InvalidDataException or IOException)
        {
            // Not a well-formed form, one that ends early, or one part over the limit.
            return new DomainError(request.ContentLength > MaxRequestSize ? FileErrors.TooLarge : ErrorCodes.InvalidRequest);
        }
    }

    /// <summary>A PDF is always a download; an image, which was re-encoded here, may be shown in the page. The content
    /// type is the checked one and <c>nosniff</c> is on every response, so the browser runs neither as anything else
    /// (FR-4). Shared computers keep no copy.</summary>
    private static IResult Send(HttpContext context, Result<FileContent> found)
    {
        if (!found.IsSuccess)
        {
            return Problems.From(found.Errors);
        }

        var file = found.Value;
        var disposition = new ContentDispositionHeaderValue(file.Type.IsImage() ? "inline" : "attachment");
        disposition.SetHttpFileName(file.Name);
        context.Response.Headers.ContentDisposition = disposition.ToString();
        context.Response.Headers.CacheControl = "private, no-store";
        return TypedResults.Stream(file.Content, file.Type.ContentType());
    }
}
