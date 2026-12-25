using Microsoft.AspNetCore.Mvc.Filters;

namespace ILWorkFlow.API.Middleware;

/// <summary>
/// Only for signed-in users: anyone else gets 401 in our Result body. A plain MVC filter that reads HttpContext.User, so it
/// needs no ASP.NET authorization and no authentication scheme. Runs before the request body is read.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public class SignedInAttribute : Attribute, IResourceFilter
{
    public virtual void OnResourceExecuting(ResourceExecutingContext context)
    {
        if (!Caller.From(context.HttpContext.User).IsAuthenticated)
            context.Result = ApiResultHelper.Create(StatusCodes.Status401Unauthorized, new { code = "unauthorized" }, "Sign in with a valid token of a registered user.");
    }

    public void OnResourceExecuted(ResourceExecutedContext context) { }
}

/// <summary>Only for configurators (<see cref="Caller.IsConfigurator"/>): other signed-in users get 403 in our Result body.</summary>
public sealed class ConfiguratorOnlyAttribute : SignedInAttribute
{
    public override void OnResourceExecuting(ResourceExecutingContext context)
    {
        base.OnResourceExecuting(context);
        if (context.Result is null && !Caller.From(context.HttpContext.User).IsConfigurator)
            context.Result = ApiResultHelper.Create(StatusCodes.Status403Forbidden, new { code = "forbidden" }, "Only configurators may do this.");
    }
}
