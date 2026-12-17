namespace ILWorkFlow.Contracts.Tasks.Requests;

/// <summary>Which tasks POST .../tasks lists: assigned (I hold), available (I could claim), history (I touched), all
/// (configurator: every task; supervisor: the monitored workflows' tasks). Same names as Elsa's UserTaskQueryScopeKind.</summary>
public enum TaskListScope { Assigned, Available, History, All }

/// <summary>An Elsa task status, by the same names as Elsa's UserTaskStatus (a unit test keeps them in step).</summary>
public enum TaskListStatus { Unassigned, Available, Assigned, Completing, TimingOut, Cancelling, Completed, TimedOut, Cancelled }

/// <summary>Whose counts GET .../dashboard-count returns: mine, or all (configurator, or a monitor's workflows).</summary>
public enum DashboardScope { Mine, All }

/// <summary>How an attribute filter compares: Eq for numbers or any text; Gt, Gte, Lt, Lte for numbers and moments (date,
/// date-time, time); Contains for text, ignoring case.</summary>
public enum SearchOperator { Eq, Gt, Gte, Lt, Lte, Contains }

/// <summary>What POST .../tasks sorts by: the task's created_at (default), updated_at, due_at (tasks without one last), priority
/// or title. Elsa's own sort keys (lowercased); ties are broken by task id, so pages never overlap.</summary>
public enum TaskSortBy { Created, Updated, Due, Priority, Title }

/// <summary>Sort direction: Asc (oldest, lowest, A first) or Desc (newest, highest, Z first).</summary>
public enum SortOrder { Asc, Desc }
