namespace BuildingHub.Contracts.Errors;

/// <summary>
/// Stable error codes returned in the <c>code</c> member of every RFC 9457 response (docs/api/README.md).
/// The client shows localized text by code; never rename a published code.
/// </summary>
public static class ErrorCodes
{
    public const string InvalidRequest = "validation.invalid_request";
    public const string Unauthorized = "access.unauthenticated";
    public const string Forbidden = "access.forbidden";
    public const string NotFound = "http.not_found";
    public const string MethodNotAllowed = "http.method_not_allowed";
    public const string Conflict = "concurrency.conflict";
    public const string PayloadTooLarge = "http.payload_too_large";
    public const string UnsupportedMediaType = "http.unsupported_media_type";
    public const string TooManyRequests = "http.too_many_requests";
    public const string ServerError = "server.error";
    public const string Unavailable = "server.unavailable";

    /// <summary>The generic code for a status when the endpoint did not give a more specific one.</summary>
    public static string ForStatus(int status) => status switch
    {
        400 => InvalidRequest,
        401 => Unauthorized,
        403 => Forbidden,
        404 => NotFound,
        405 => MethodNotAllowed,
        409 => Conflict,
        413 => PayloadTooLarge,
        415 => UnsupportedMediaType,
        429 => TooManyRequests,
        503 => Unavailable,
        _ when status >= 500 => ServerError,
        _ => InvalidRequest,
    };
}
