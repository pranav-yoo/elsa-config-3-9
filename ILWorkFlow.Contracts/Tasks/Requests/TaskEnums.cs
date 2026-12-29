namespace ILWorkFlow.Contracts.Tasks.Requests;

/// <summary>Which instances POST .../tasks lists, one row each (from il_workflow.workflow_instances), whatever number of tasks it has had. Each
/// matches the dashboard count of the same name. Available: an open task nobody holds waits in my bucket. Pending: I hold a task. Both are
/// always my own. Running: open and not waiting for me: raised by me or with a task I completed, and anyone's in the workflows I monitor
/// (a configurator: every workflow). Completed: the same, finished. mine leaves out what is only anyone's. All: every submitted instance
/// (configurator) or the monitored workflows' (a monitor whose role may view tasks).</summary>
public enum TaskListScope { Available, Pending, Running, Completed, All }

/// <summary>An Elsa task status, by the same names as Elsa's UserTaskStatus (a unit test keeps them in step).</summary>
public enum TaskListStatus { Unassigned, Available, Assigned, Completing, TimingOut, Cancelling, Completed, TimedOut, Cancelled }


/// <summary>Sort direction: Asc (oldest, lowest, A first) or Desc (newest, highest, Z first).</summary>
public enum SortOrder { Asc, Desc }
