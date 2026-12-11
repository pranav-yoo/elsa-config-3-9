using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;

namespace ILWorkFlow.API.Common;

/// <summary>
/// Builds every <see cref="Result{T}"/> response. Controllers return <see cref="Ok"/>, <see cref="Accepted"/> or
/// <see cref="Conflict"/>; middleware writes errors with <see cref="WriteErrorAsync"/>.
/// </summary>
public static class ApiResultHelper
{
    /// <summary>Message used for any 2xx result that has no message of its own.</summary>
    public const string DefaultSuccessMessage = "Executed Successfully";

    public static ObjectResult Ok<T>(T data, params string[] messages) => Create(StatusCodes.Status200OK, data, messages);
    public static ObjectResult Accepted<T>(T data, params string[] messages) => Create(StatusCodes.Status202Accepted, data, messages);

    /// <summary>
    /// Writes an error from middleware. Under /api/* it is a Result whose data holds a machine-readable code (and field errors);
    /// Elsa's /elsa/api/* endpoints keep Elsa's own { code, message } shape.
    /// </summary>
    public static Task WriteErrorAsync(HttpContext http, int status, string code, string message, object? errors = null) =>
        WriteErrorAsync(http, status, code, [message], errors);

    /// <summary>An error with several messages, each shown as its own entry in <c>messages</c> (validation failures).</summary>
    public static Task WriteErrorAsync(HttpContext http, int status, string code, string[] messages, object? errors = null)
    {
        var message = string.Join(" ", messages);
        http.Response.StatusCode = status;
        if (!http.Request.Path.StartsWithSegments("/api"))
            return errors is null ? http.Response.WriteAsJsonAsync(new { code, message }) : http.Response.WriteAsJsonAsync(new { code, errors });

        var data = errors is null ? new { code } : (object)new { code, errors };
        // Execute it like a controller result, so it uses the same JSON settings (snake_case) as the controllers.
        return Create(status, data, messages).ExecuteResultAsync(new ActionContext(http, http.GetRouteData(), new ActionDescriptor()));
    }

    public static ObjectResult Create<T>(int statusCode, T? data, params string[] messages)
    {
        var list = messages.Where(message => !string.IsNullOrWhiteSpace(message)).ToList();
        if (list.Count == 0 && statusCode is >= 200 and <= 299) list.Add(DefaultSuccessMessage);
        return new(new Result<T>(statusCode, list, data)) { StatusCode = statusCode };
    }
}
