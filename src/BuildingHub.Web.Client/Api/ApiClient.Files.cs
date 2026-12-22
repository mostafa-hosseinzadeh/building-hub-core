using System.Net.Http.Headers;
using BuildingHub.Contracts.Files;

namespace BuildingHub.Web.Client.Api;

/// <summary>Files (R-0017): an upload first, then its id in the request that saves the record it belongs to.</summary>
public sealed partial class ApiClient
{
    public Task<ApiResult<FileItem>> UploadFileAsync(string name, string contentType, byte[] content) =>
        SendAsync<FileItem>(
            () =>
            {
                var file = new ByteArrayContent(content);
                if (MediaTypeHeaderValue.TryParse(contentType, out var type))
                {
                    file.Headers.ContentType = type;
                }

                return Post("files", new MultipartFormDataContent { { file, "file", name } });
            },
            retry: false,
            UploadTimeout,
            CancellationToken.None);

    /// <summary>The address of a file for a link the browser opens with the session's cookie: of a record of the
    /// building entered, or with <paramref name="inBuilding"/> false of a record outside any building.</summary>
    public string FileAddress(long id, bool inBuilding) => Prefix + (inBuilding ? InBuilding($"files/{id}") : $"files/{id}");
}
