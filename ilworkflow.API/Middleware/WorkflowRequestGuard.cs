using System.Security.Claims;

namespace IlWorkflow.API.Middleware;

/// <summary>
/// Two rules for every request, before the endpoint runs:
/// <list type="bullet">
/// <item>/api/*: a token with a "tenant" claim is refused (this version supports the default organization only).</item>
/// <item>Swagger preview (in-memory Elsa, no PostgreSQL): every write except login is refused, so nothing mixes with real data.</item>
/// </list>
/// Errors are thrown as exceptions and turned into responses by <see cref="ExceptionHandlingMiddleware"/>.
/// </summary>
public sealed class WorkflowRequestGuard(RequestDelegate next, IConfiguration configuration, IHostEnvironment environment)
{
    private readonly bool _preview = environment.IsDevelopment() && configuration.GetValue<bool>("SwaggerPreview");

    public Task InvokeAsync(HttpContext http)
    {
        var path = http.Request.Path.Value ?? "";
        if (path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(http.User.FindFirstValue("tenant")))
            throw new ApiException(403, "This version supports the default organization only.");

        var isRead = HttpMethods.IsGet(http.Request.Method) || HttpMethods.IsHead(http.Request.Method);
        var isLogin = path.TrimEnd('/').Equals("/elsa/api/identity/login", StringComparison.OrdinalIgnoreCase);
        if (_preview && !isRead && !isLogin)
            throw new ApiException(503, "Swagger preview is documentation-only. Set SwaggerPreview=false and configure PostgreSQL.");

        return next(http);
    }
}
