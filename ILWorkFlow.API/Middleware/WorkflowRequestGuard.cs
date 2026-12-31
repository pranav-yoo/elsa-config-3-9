namespace ILWorkFlow.API.Middleware;

/// <summary>
/// Runs for every request, before the endpoint: on /api/*, a token with a "tenant" claim is refused (this version supports the
/// default organization only). Errors are thrown and turned into responses by <see cref="ExceptionHandlingMiddleware"/>.
/// </summary>
public sealed class WorkflowRequestGuard(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext http)
    {
        var path = http.Request.Path.Value ?? "";
        if (path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase) && Caller.From(http.User).Tenant != "")
            throw new DomainException(ErrorCode.Forbidden, "This version supports the default organization only.");

        return next(http);
    }
}
