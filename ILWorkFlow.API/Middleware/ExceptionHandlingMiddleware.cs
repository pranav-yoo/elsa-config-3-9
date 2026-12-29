using System.Text.Json;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ILWorkFlow.API.Middleware;

/// <summary>
/// Turns known exceptions into clean HTTP errors, so code anywhere can simply <c>throw</c>.
/// Under /api/* the body is a <see cref="Result{T}"/>; anywhere else it is { code, message }.
/// Anything else becomes a 500 with the same Result body; the details are only logged, never sent to the caller.
/// </summary>
public sealed class ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext http)
    {
        try
        {
            await next(http);
        }
        catch (ValidationException exception)
        {
            var errors = exception.Errors.Select(error => new { field = error.PropertyName, message = error.ErrorMessage }).ToArray();
            await ApiResultHelper.WriteErrorAsync(http, 400, "validation_failed", errors.Select(error => error.message).ToArray(), errors);
        }
        catch (DomainException exception)
        {
            var errors = exception.Errors.Any(error => error.Field is not null)
                ? exception.Errors.Select(error => new { field = error.Field, message = error.Message }).ToArray()
                : null;
            await ApiResultHelper.WriteErrorAsync(http, StatusOf(exception.Error.Code),
                JsonNamingPolicy.SnakeCaseLower.ConvertName(exception.Error.Code.ToString()),
                exception.Errors.Select(error => error.Message).ToArray(), errors);
        }
        catch (Elsa.UserTasks.Contracts.UserTaskRevisionConflictException)
        {
            await ApiResultHelper.WriteErrorAsync(http, 400, "revision_conflict", "The task changed. Read it again and retry with the current revision.");
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Two identical task commands raced; the database unique index caught the second one.
            await ApiResultHelper.WriteErrorAsync(http, 400, "operation_conflict", "A competing operation was already recorded. Reload the task before retrying.");
        }
        catch (DbUpdateConcurrencyException)
        {
            await ApiResultHelper.WriteErrorAsync(http, 400, "revision_conflict", "The record changed. Read the current revision and retry.");
        }
        catch (BadHttpRequestException exception)
        {
            await ApiResultHelper.WriteErrorAsync(http, exception.StatusCode, "invalid_request", "Check request size and content type.");
        }
        catch (JsonException)
        {
            await ApiResultHelper.WriteErrorAsync(http, 400, "invalid_json", "Check JSON types, enum names and required objects.");
        }
        // A cancelled operation (caller gone, timeout) is not a server error: let it end the request quietly.
        catch (Exception exception) when (exception is not OperationCanceledException && !http.Response.HasStarted)
        {
            logger.LogError(exception, "Unhandled error on {Method} {Path}", http.Request.Method, http.Request.Path);
            await ApiResultHelper.WriteErrorAsync(http, 500, "server_error", "Something went wrong. Quote the trace_id when you report it.");
        }
    }

    /// <summary>
    /// HTTP status for an office <see cref="ErrorCode"/>. Anything else (a conflict) is raised through
    /// <see cref="Errors.Conflict"/>, and answers 400; the code in the body (conflict) tells it from a validation error.
    /// </summary>
    public static int StatusOf(ErrorCode code) => code switch
    {
        ErrorCode.Validation => StatusCodes.Status400BadRequest,
        ErrorCode.NotFound => StatusCodes.Status404NotFound,
        ErrorCode.Forbidden => StatusCodes.Status403Forbidden,
        ErrorCode.ServiceUnavailable => StatusCodes.Status503ServiceUnavailable,
        _ => StatusCodes.Status400BadRequest
    };
}
