namespace ILWorkFlow.Contracts.Tasks.Requests;

/// <summary>Which tasks POST .../tasks lists; each matches the dashboard count of the same name. Available: open tasks nobody
/// holds that I could claim. Pending: tasks I hold that are still open. All: every task (configurator) or the monitored
/// workflows' tasks (supervisor). Running and completed work is per instance: POST .../workflow-instances/search with mine.</summary>
public enum TaskListScope { Available, Pending, All }

/// <summary>An Elsa task status, by the same names as Elsa's UserTaskStatus (a unit test keeps them in step).</summary>
public enum TaskListStatus { Unassigned, Available, Assigned, Completing, TimingOut, Cancelling, Completed, TimedOut, Cancelled }



/// <summary>What POST .../tasks sorts by: the task's created_at (default), updated_at, due_at (tasks without one last), priority
/// or title. Elsa's own sort keys (lowercased); ties are broken by task id, so pages never overlap.</summary>
public enum TaskSortBy { Created, Updated, Due, Priority, Title }

/// <summary>Sort direction: Asc (oldest, lowest, A first) or Desc (newest, highest, Z first).</summary>
public enum SortOrder { Asc, Desc }
