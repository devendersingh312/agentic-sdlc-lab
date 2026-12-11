using System.Text.Json;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.Net.Http.Headers;

namespace DocFlow.Api.Auth;

public static class AuthHttp
{
    public const string CookieName = "__Host-DocFlow.Auth";
    public const string AntiforgeryHeader = "X-CSRF-Token";
    public const string CredentialRateLimit = "auth-credentials";
    private const int CredentialBodyLimit = 8 * 1024;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static IResult Problem(int status, string code, string title, string? detail = null) =>
        Results.Problem(
            statusCode: status,
            title: title,
            detail: detail,
            extensions: new Dictionary<string, object?> { ["code"] = code });

    public static IResult RetryLater() =>
        Problem(503, "RETRY_LATER", "Service temporarily unavailable", "Please try again.");

    public static IResult SignInRequired(bool hadCookie) =>
        hadCookie
            ? Problem(401, "SESSION_ENDED", "Session ended", "Please sign in again.")
            : Problem(401, "SIGN_IN_REQUIRED", "Sign-in required", "Please sign in.");

    public static async Task<IResult?> ValidateAntiforgeryAsync(HttpContext context, IAntiforgery antiforgery)
    {
        if (await antiforgery.IsRequestValidAsync(context))
        {
            return null;
        }

        return Problem(403, "ANTIFORGERY_INVALID", "Antiforgery validation failed",
            "Refresh the request token and try again.");
    }

    public static async Task<(T? Credentials, IResult? Error)> ReadCredentialsAsync<T>(HttpRequest request)
        where T : class
    {
        if (!MediaTypeHeaderValue.TryParse(request.ContentType, out var contentType)
            || !string.Equals(contentType.MediaType.Value, "application/json", StringComparison.OrdinalIgnoreCase))
        {
            return (null, Problem(415, "UNSUPPORTED_MEDIA_TYPE", "Unsupported media type",
                "Submit the request as application/json."));
        }

        if (request.ContentLength > CredentialBodyLimit)
        {
            return (null, RequestTooLarge());
        }

        // Request bodies may arrive without Content-Length.
        var buffer = new byte[CredentialBodyLimit + 1];
        var size = await request.Body.ReadAtLeastAsync(buffer, buffer.Length, false, request.HttpContext.RequestAborted);
        if (size > CredentialBodyLimit)
        {
            return (null, RequestTooLarge());
        }

        try
        {
            var credentials = JsonSerializer.Deserialize<T>(buffer.AsSpan(0, size), JsonOptions);
            if (credentials is not null)
            {
                return (credentials, null);
            }
        }
        catch (JsonException)
        {
            // Parser errors can include request data. Return a fixed message.
        }

        return (null, Problem(400, "VALIDATION_FAILED", "Invalid request", "Submit a valid JSON object."));
    }

    private static IResult RequestTooLarge() =>
        Problem(413, "REQUEST_TOO_LARGE", "Request too large", "The credential request exceeds 8 KiB.");
}
