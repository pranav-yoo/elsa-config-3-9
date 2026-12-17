namespace ILWorkFlow.Contracts.Tasks.Requests;

/// <summary>Which tasks POST .../tasks lists; each matches the dashboard count of the same name. Available: open tasks nobody
/// holds that I could claim. Pending: tasks I hold that are still open. All: every task (configurator) or the monitored
/// workflows' tasks (a monitor whose role may view tasks). Running and completed work is per instance: POST .../workflow-instances/search with mine.</summary>
public enum TaskListScope { Available, Pending, All }

/// <summary>An Elsa task status, by the same names as Elsa's UserTaskStatus (a unit test keeps them in step).</summary>
public enum TaskListStatus { Unassigned, Available, Assigned, Completing, TimingOut, Cancelling, Completed, TimedOut, Cancelled }


/// <summary>Sort direction: Asc (oldest, lowest, A first) or Desc (newest, highest, Z first).</summary>
public enum SortOrder { Asc, Desc }
