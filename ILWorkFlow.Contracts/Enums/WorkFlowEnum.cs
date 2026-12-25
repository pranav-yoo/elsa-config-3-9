namespace ILWorkFlow.Contracts.Enums;

/// <summary>
/// Stand-in for the office <c>Contracts/Enums/WorkFlowEnum.cs</c>: only the error codes this engine raises.
/// Do not copy this file; add any of these values the office <c>ErrorCode</c> lacks (see MIGRATION.md).
/// </summary>
public static class WorkFlowEnum
{
    public enum ErrorCode
    {
        Validation,
        NotFound,
        Forbidden,
        Conflict,
        ServiceUnavailable
    }
}
