using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;

namespace ILWorkFlow.API.Middleware;

/// <summary>
/// Answers a request refused by [Authorize] with our Result body: 403 when the caller's role is not enough, 401 when there
/// is no known caller. ASP.NET's default asks the authentication scheme to answer: an empty body, or a 500 when none is registered.
/// </summary>
public sealed class AuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    public Task HandleAsync(RequestDelegate next, HttpContext http, AuthorizationPolicy policy, PolicyAuthorizationResult result)
    {
        if (result.Succeeded) return next(http);
        // The only policy is "WorkflowConfigurator".
        if (result.Forbidden)
            return ApiResultHelper.WriteErrorAsync(http, StatusCodes.Status403Forbidden, "forbidden", "Only configurators may do this.");

        http.Response.Headers.WWWAuthenticate = "Bearer";
        return ApiResultHelper.WriteErrorAsync(http, StatusCodes.Status401Unauthorized, "unauthorized", "Sign in with a valid token of a registered user.");
    }
}
