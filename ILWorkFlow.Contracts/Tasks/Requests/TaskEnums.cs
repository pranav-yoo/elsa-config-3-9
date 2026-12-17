namespace ILWorkFlow.Contracts.Tasks.Requests;

/// <summary>Which tasks POST .../tasks lists; each matches the dashboard count of the same name. Available: open tasks nobody
/// holds that I could claim. Pending: tasks I hold that are still open. Completed: tasks I completed. All: every task
/// (configurator) or the monitored workflows' tasks (supervisor).</summary>
public enum TaskListScope { Available, Pending, Completed, All }

/// <summary>An Elsa task status, by the same names as Elsa's UserTaskStatus (a unit test keeps them in step).</summary>
public enum TaskListStatus { Unassigned, Available, Assigned, Completing, TimingOut, Cancelling, Completed, TimedOut, Cancelled }


/// <summary>How an attribute filter compares: Eq for numbers or any text; Gt, Gte, Lt, Lte for numbers and moments (date,
/// date-time, time); Contains for text, ignoring case.</summary>
public enum SearchOperator { Eq, Gt, Gte, Lt, Lte, Contains }

/// <summary>What POST .../tasks sorts by: the task's created_at (default), updated_at, due_at (tasks without one last), priority
/// or title. Elsa's own sort keys (lowercased); ties are broken by task id, so pages never overlap.</summary>
public enum TaskSortBy { Created, Updated, Due, Priority, Title }

/// <summary>Sort direction: Asc (oldest, lowest, A first) or Desc (newest, highest, Z first).</summary>
public enum SortOrder { Asc, Desc }
