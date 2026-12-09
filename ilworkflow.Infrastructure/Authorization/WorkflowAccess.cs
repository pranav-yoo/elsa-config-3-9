namespace IlWorkflow.Infrastructure.Authorization;

/// <summary>
/// The ticket access rules that depend only on the caller and the workflow's setup: who may raise, read and list
/// tickets. Elsa task participants may also read a ticket; that part needs Elsa and lives in WorkflowAccessService.
/// </summary>
public static class WorkflowAccess
{
    /// <summary>Configurators, the requester and the workflow's monitors may read a ticket.</summary>
    public static bool CanRead(Caller caller, string? requester, WorkflowSetup setup) =>
        caller.IsConfigurator || (caller.Id is not null && requester == caller.Id) || IsMonitor(caller, setup);

    /// <summary>A member of one of the workflow's monitor groups.</summary>
    public static bool IsMonitor(Caller caller, WorkflowSetup setup) => (setup.MonitorGroups ?? []).Any(caller.Groups.Contains);

    /// <summary>Raising any ticket needs Elsa's execute permission; checked before the workflow is looked up.</summary>
    public static bool CanSubmit(Caller caller) => caller.Can("workflows/definitions", "execute");

    /// <summary>When the workflow names requester groups, only their members (or configurators) may raise tickets for it.</summary>
    public static bool CanRaise(Caller caller, WorkflowSetup setup) => CanSubmit(caller) &&
        (setup.RequesterGroups is not { Length: > 0 } allowed || caller.IsConfigurator || allowed.Any(caller.Groups.Contains));

    /// <summary>Listing every ticket (scope=all) is for configurators only.</summary>
    public static bool CanListAll(Caller caller) => caller.IsConfigurator;
}
