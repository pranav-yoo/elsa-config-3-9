using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;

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
    /// any other path gets a plain { code, message }.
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

    /// <summary>
    /// The 400 for a request ASP.NET could not read (wrong JSON type, unknown enum name, a missing [Required] field or body),
    /// in the same shape as our validation errors: one message per field, and data { code: validation_failed, errors }.
    /// ASP.NET's own wording names .NET types and properties, so it is replaced with the snake_case field name.
    /// </summary>
    public static IActionResult InvalidRequest(ActionContext context)
    {
        var errors = context.ModelState
            .SelectMany(entry => entry.Value!.Errors.Select(error => (Field: Broken(error) ? "body" : Field(entry.Key), Error: error)))
            .Select(e => new { field = e.Field, message = Message(e.Field, e.Error) })
            .Distinct().ToArray();
        return Create(StatusCodes.Status400BadRequest, new { code = "validation_failed", errors }, errors.Select(e => e.message).ToArray());
    }

    // "$.filters[0].operator" -> "filters[0].operator"; "WorkflowVersion" -> "workflow_version"; "" (the body) -> "body".
    private static string Field(string key)
    {
        var path = key.TrimStart('$').TrimStart('.');
        return path.Length == 0 ? "body" : string.Join('.', path.Split('.').Select(JsonNamingPolicy.SnakeCaseLower.ConvertName));
    }

    // The body is not JSON at all (System.Text.Json reports where it stopped reading).
    private static bool Broken(ModelError error) => error.Exception is null && error.ErrorMessage.Contains("| LineNumber:", StringComparison.Ordinal)
        && !error.ErrorMessage.StartsWith("The JSON value", StringComparison.Ordinal);

    private static string Message(string field, ModelError error) =>
        Broken(error) ? "The body is not valid JSON."
        : error.Exception is not null || error.ErrorMessage.StartsWith("The JSON value", StringComparison.Ordinal) ? $"{field} has an invalid value."
        : error.ErrorMessage.EndsWith("field is required.", StringComparison.Ordinal) ? $"{field} is required."
        : error.ErrorMessage; // e.g. "A non-empty request body is required."

    public static ObjectResult Create<T>(int statusCode, T? data, params string[] messages)
    {
        var list = messages.Where(message => !string.IsNullOrWhiteSpace(message)).ToList();
        if (list.Count == 0 && statusCode is >= 200 and <= 299) list.Add(DefaultSuccessMessage);
        return new(new Result<T>(statusCode, list, data)) { StatusCode = statusCode };
    }
}
