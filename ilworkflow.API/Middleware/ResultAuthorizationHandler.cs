using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;

namespace IlWorkflow.API.Middleware;

/// <summary>
/// Answers a missing or invalid token (401) and a refused policy (403) on /api/* with the same Result body as every
/// other error. Elsa's own /elsa/api/* endpoints keep ASP.NET's default answers.
/// </summary>
public sealed class ResultAuthorizationHandler : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _default = new();

    public Task HandleAsync(RequestDelegate next, HttpContext http, AuthorizationPolicy policy, PolicyAuthorizationResult result)
    {
        if (!http.Request.Path.StartsWithSegments("/api"))
            return _default.HandleAsync(next, http, policy, result);

        if (result.Challenged)
        {
            http.Response.Headers.WWWAuthenticate = "Bearer";
            return ApiResultHelper.WriteErrorAsync(http, StatusCodes.Status401Unauthorized, "unauthorized", "Sign in first: send a valid bearer token.");
        }
        if (result.Forbidden)
            return ApiResultHelper.WriteErrorAsync(http, StatusCodes.Status403Forbidden, "forbidden", "You are not allowed to do this.");

        return _default.HandleAsync(next, http, policy, result);
    }
}
