namespace ILWorkFlow.Contracts.Tasks.Requests;

/// <summary>Which tasks POST .../tasks lists; each matches the dashboard count of the same name, so a configurator gets everyone's, and
/// a monitor everyone's in the workflows they monitor plus their own elsewhere, unless the request says mine. One's own: Available: open tasks nobody
/// holds that I could claim. Pending: tasks I hold that are still open. Running: open instances I raised or completed a task on
/// where I hold no task, one row each (its newest open task). Completed: the finished ones, one row each (its last completed task). All: every task (configurator) or the monitored
/// workflows' tasks (a monitor whose role may view tasks).</summary>
public enum TaskListScope { Available, Pending, Running, Completed, All }

/// <summary>An Elsa task status, by the same names as Elsa's UserTaskStatus (a unit test keeps them in step).</summary>
public enum TaskListStatus { Unassigned, Available, Assigned, Completing, TimingOut, Cancelling, Completed, TimedOut, Cancelled }


/// <summary>Sort direction: Asc (oldest, lowest, A first) or Desc (newest, highest, Z first).</summary>
public enum SortOrder { Asc, Desc }
