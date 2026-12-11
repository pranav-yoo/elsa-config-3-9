using static ILWorkFlow.Contracts.Enums.WorkFlowEnum;

namespace ILWorkFlow.Contracts.Common;

/// <summary>A single failure, optionally attributable to one input field.</summary>
public sealed record DomainError(ErrorCode Code, string Message, string? Field = null)
{
    public override string ToString() =>
        Field is null ? $"{Code}: {Message}" : $"{Code} [{Field}]: {Message}";
}

/// <summary>
/// Raised by the domain and application layers and translated to RFC 7807 ProblemDetails at the API
/// boundary. Carries a structured <see cref="DomainError"/> rather than only a message, so the HTTP
/// status and the error code are derived rather than guessed from exception type.
/// </summary>
public class DomainException(DomainError error, Exception? inner = null)
    : Exception(error.Message, inner)
{
    public DomainError Error { get; } = error;

    public IReadOnlyList<DomainError> Errors { get; init; } = [error];

    public DomainException(ErrorCode code, string message, string? field = null)
        : this(new DomainError(code, message, field)) { }

    public static DomainException Multiple(IReadOnlyList<DomainError> errors) =>
        new(errors[0]) { Errors = errors };
}

/// <summary>Convenience factories so call sites read as intent rather than plumbing.</summary>
public static class Errors
{
    public static DomainException NotFound(string what, object id) =>
        new(ErrorCode.NotFound, $"{what} '{id}' was not found.");

    public static DomainException Validation(string message, string? field = null) =>
        new(ErrorCode.Validation, message, field);

    public static DomainException Conflict(ErrorCode code, string message, string? field = null) =>
        new(code, message, field);
}
