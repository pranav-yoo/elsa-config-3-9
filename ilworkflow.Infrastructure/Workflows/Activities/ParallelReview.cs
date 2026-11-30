using Elsa.Extensions;
using Elsa.UserTasks.Models;
using Elsa.Workflows;
using Elsa.Workflows.Activities.Flowchart.Attributes;
using Elsa.Workflows.Attributes;
using Elsa.Workflows.Models;

namespace IlWorkflow.Infrastructure.Workflows;

/// <summary>
/// A parallel fork: opens one <see cref="TicketReview"/> task per branch stage at the same time.
/// Join All continues after every branch reached the join stage; Join Any continues after the first one.
/// A branch action that ends the ticket stops the fork at once. Finishing the fork cancels the other open tasks.
/// The branches are children of this activity (not flowchart nodes), so cancelling them is clean for Elsa.
/// </summary>
[Activity("Tickets", "Tickets", "Runs parallel reviews and continues when All or Any branch is done.")]
[FlowNode(Continue, End)]
public sealed class ParallelReview : Activity
{
    /// <summary>Outcome ports: the fork is done and the ticket goes to the join stage, or a branch ended the ticket.</summary>
    public const string Continue = "Continue";
    public const string End = "End";

    private const string ArrivedKey = "arrived";

    /// <summary>The setup snapshot, used to find where each pressed action leads.</summary>
    [Input] public Input<string> ConfigurationJson { get; set; } = null!;
    /// <summary>"All" or "Any".</summary>
    [Input] public Input<string> Join { get; set; } = null!;
    public ICollection<IActivity> Branches { get; set; } = [];

    protected override async ValueTask ExecuteAsync(ActivityExecutionContext context) =>
        await context.ScheduleActivities(Branches, OnBranchCompletedAsync);

    private async ValueTask OnBranchCompletedAsync(ActivityCompletedContext completed)
    {
        var context = completed.TargetContext;
        var branch = (TicketReview)completed.ChildContext.Activity;
        var stimulus = completed.ChildContext.GetWorkflowInput<UserTaskStimulus>(Elsa.UserTasks.Activities.UserTask.InputKey);

        var setup = Core.Common.ConfigurationJson.Read<WorkflowSetup>(ConfigurationJson.Get(context));
        var action = setup.FindStage(branch.StageKey.Get(completed.ChildContext))!.Actions!
            .First(x => string.Equals(x.ActionKey, stimulus.ActionKey, StringComparison.OrdinalIgnoreCase));
        // A branch goes to the join stage or ends the ticket; its rules can choose between the two.
        var (route, _) = RuleEvaluator.ChooseRoute(action, TicketState.GetAttributes(context.WorkflowExecutionContext));

        if (route.Kind == DestinationKind.End)
        {
            await context.CompleteActivityWithOutcomesAsync(End);
            return;
        }

        var arrived = context.GetProperty<int>(ArrivedKey) + 1;
        context.SetProperty(ArrivedKey, arrived);
        if (Join.Get(context) == nameof(JoinMode.Any) || arrived == Branches.Count)
            await context.CompleteActivityWithOutcomesAsync(Continue);
    }
}
