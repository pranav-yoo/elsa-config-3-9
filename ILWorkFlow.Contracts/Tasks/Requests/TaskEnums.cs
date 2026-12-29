namespace ILWorkFlow.Contracts.Tasks.Requests;

/// <summary>Which instances POST .../tasks lists, one row each (from il_workflow.workflow_instances), whatever number of tasks it has had. Each
/// matches the dashboard count of the same name, so a configurator gets everyone's, and a monitor everyone's in the workflows they monitor
/// plus their own elsewhere, unless the request says mine. One's own: Available: with an open task nobody holds that I could claim. Pending:
/// with a task I hold. Running: open, raised by me or with a task I completed, where I hold no task. Completed: those finished. All: every
/// submitted instance (configurator) or the monitored workflows' (a monitor whose role may view tasks).</summary>
public enum TaskListScope { Available, Pending, Running, Completed, All }

/// <summary>An Elsa task status, by the same names as Elsa's UserTaskStatus (a unit test keeps them in step).</summary>
public enum TaskListStatus { Unassigned, Available, Assigned, Completing, TimingOut, Cancelling, Completed, TimedOut, Cancelled }


/// <summary>Sort direction: Asc (oldest, lowest, A first) or Desc (newest, highest, Z first).</summary>
public enum SortOrder { Asc, Desc }
