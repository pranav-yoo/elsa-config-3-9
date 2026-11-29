using System.Diagnostics;

namespace IlWorkflow.Contracts.Common;

/// <summary>
/// Standard response body for every /api/* endpoint: <c>{ trace_id, status_code, messages, data }</c>.
/// The snake_case names come from the API's JSON naming policy.
/// </summary>
public sealed class Result<T>(int statusCode, IEnumerable<string> messages, T? data)
{
    /// <summary>The request's trace ID, to find it in the server logs.</summary>
    public string TraceId { get; } = Activity.Current?.TraceId.ToString() ?? "";
    public int StatusCode { get; } = statusCode;
    public IEnumerable<string> Messages { get; } = messages;
    public T? Data { get; } = data;
}
