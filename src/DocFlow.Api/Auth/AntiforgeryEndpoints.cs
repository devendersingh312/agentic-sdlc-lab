using Microsoft.AspNetCore.Antiforgery;

namespace DocFlow.Api.Auth;

public static class AntiforgeryEndpoints
{
    public static void MapAntiforgeryEndpoint(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/auth/antiforgery", (HttpContext context, IAntiforgery antiforgery) =>
        {
            var tokens = antiforgery.GetAndStoreTokens(context);
            return Results.Ok(new { requestToken = tokens.RequestToken });
        }).AllowAnonymous();
    }
}
