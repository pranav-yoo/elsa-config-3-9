using System.Text.Json;
using System.Text.Json.Serialization;
using Elsa.Expressions.Models;
using Elsa.Extensions;
using Elsa.UserTasks.Activities;
using Elsa.UserTasks.Contracts;
using Elsa.UserTasks.Models;
using Elsa.Workflows;
using Elsa.Workflows.Activities.Flowchart.Attributes;
using Elsa.Workflows.Attributes;
using Elsa.Workflows.Models;
using UserTask = Elsa.UserTasks.Activities.UserTask;

namespace IlWorkflow.Infrastructure.Workflows;

/// <summary>
/// One stage visit: creates a native Elsa <see cref="UserTask"/> and waits until a user completes it.
///
/// How it works:
/// 1. <see cref="ExecuteAsync"/> decides who gets the task and saves that on this activity's context.
/// 2. It schedules the child <see cref="Review"/> user task. The workflow now SUSPENDS and is saved to the database.
/// 3. When a user completes the task, Elsa resumes the workflow and calls <see cref="OnReviewCompletedAsync"/>.
/// 4. The activity finishes with an outcome named after the pressed button (for example "APPROVE"),
///    and the flowchart follows the connection with that name.
///
/// The same activity is used for correction tasks (Correction = true): the requester gets a RESUBMIT button.
/// </summary>
[Activity("Tickets", "Tickets", "Creates one approval or correction task and waits for the decision.")]
[FlowNode(ResubmitPort)]
public sealed class TicketReview : Activity
{
    /// <summary>Task type of a correction task. Review tasks use <see cref="StageTaskType"/>.</summary>
    public const string CorrectionTaskType = "configured-ticket:correction";

    /// <summary>Task type of a stage's review task, for example "configured-ticket:stage:A". Round robin counts these.</summary>
    public static string StageTaskType(string stageKey) => "configured-ticket:stage:" + stageKey;

    /// <summary>Outcome port of a correction task: the requester resubmitted. Other tasks leave through a port named after the pressed action key.</summary>
    public const string ResubmitPort = "Resubmit";

    // Values saved on this activity's context in ExecuteAsync and read back by the user task (keys of the property bag).
    private const string SetupKey = "schema";
    private const string StageKeyKey = "stageKey";
    private const string AssignmentKey = "assignment";
    private const string CorrectionKey = "correction";
    private const string TitleKey = "title";
    private const string NamesKey = "displayNames";

    /// <summary>The setup snapshot this workflow version was built from (never the latest editable draft).</summary>
    [Input] public Input<string> ConfigurationJson { get; set; } = null!;
    [Input] public Input<string> StageKey { get; set; } = null!;
    /// <summary>True for a "correct and resubmit" task for the requester.</summary>
    [Input] public Input<bool> Correction { get; set; } = new(false);

    [JsonIgnore, Port("Review")] public UserTask Review { get; set; }

    public TicketReview()
    {
        // These lambdas run when Elsa creates the task. "Owner(ctx)" is this TicketReview's context,
        // where ExecuteAsync stored the values.
        Review = new UserTask
        {
            Id = "review",
            TaskType = new(ctx => Owner(ctx).GetProperty<bool>(CorrectionKey) ? CorrectionTaskType : StageTaskType(Owner(ctx).GetProperty<string>(StageKeyKey)!)),
            Title = new(ctx => Owner(ctx).GetProperty<string>(TitleKey)!),
            Summary = new(ctx => GetAssignment(Owner(ctx)).Blocked ? "Assignment blocked. Supervisor reassignment required." : GetStage(Owner(ctx)).StageDescription ?? "Review this request."),
            Reference = new(ctx => Owner(ctx).WorkflowExecutionContext.CorrelationId),
            Requester = new(ctx => Person(Owner(ctx), TicketState.GetRequester(Owner(ctx).WorkflowExecutionContext))),
            CandidateUsers = new(ctx => GetAssignment(Owner(ctx)).Candidates.Select(id => Person(Owner(ctx), id)).ToArray()),
            Assignee = new(ctx => GetAssignment(Owner(ctx)).Assignee is { } id ? Person(Owner(ctx), id) : null),
            // Snapshot: keep the candidate list as it was when the task was created.
            MembershipResolutionMode = new(UserTaskMembershipResolutionMode.Snapshot),
            TaskData = new(ctx => TicketState.GetAttributes(Owner(ctx).WorkflowExecutionContext)),
            ActionDefinitions = new(ctx => GetButtons(Owner(ctx))),
            // TicketFormProvider validates the completion data. The key tells it which stage's rules apply.
            Form = new(ctx => new UserTaskFormReference(TicketFormProvider.ProviderName, FormKey(Owner(ctx)), Owner(ctx).GetProperty<string>(SetupKey)))
        };
    }

    protected override async ValueTask ExecuteAsync(ActivityExecutionContext context)
    {
        var setupJson = ConfigurationJson.Get(context);
        var setup = Core.Common.ConfigurationJson.Read<WorkflowSetup>(setupJson);
        var stage = setup.FindStage(StageKey.Get(context)) ?? throw new InvalidOperationException($"Unknown stage '{StageKey.Get(context)}'.");
        var correction = Correction.Get(context);
        var workflow = context.WorkflowExecutionContext;

        // A correction always goes back to the requester. A review goes to the stage's members.
        var requester = TicketState.GetRequester(workflow);
        var assignment = correction
            ? new ResolvedAssignment([requester], requester, false)
            : await context.GetRequiredService<AssignmentResolver>().ResolveAsync(stage.Assignment, TicketState.GetAttributes(workflow),
                workflow.Workflow.Identity.DefinitionId, stage.StageKey, context.CancellationToken);

        context.SetProperty(SetupKey, setupJson);
        context.SetProperty(StageKeyKey, stage.StageKey);
        context.SetProperty(AssignmentKey, Core.Common.ConfigurationJson.Write(assignment));
        context.SetProperty(CorrectionKey, correction);
        context.SetProperty(TitleKey, correction ? "Correct and resubmit: " + stage.StageTitle : stage.StageTitle);
        context.SetProperty(NamesKey, Core.Common.ConfigurationJson.Write(await ResolveNamesAsync(context, [requester, .. assignment.Candidates])));

        workflow.Output[TicketState.CurrentStage] = stage.StageKey;

        await context.ScheduleActivityAsync(Review, OnReviewCompletedAsync);
    }

    private async ValueTask OnReviewCompletedAsync(ActivityCompletedContext completed)
    {
        var context = completed.TargetContext;
        var workflow = context.WorkflowExecutionContext;
        var stimulus = context.GetWorkflowInput<UserTaskStimulus>(UserTask.InputKey);

        if (context.GetProperty<bool>(CorrectionKey))
        {
            // TicketFormProvider has already checked the data shape.
            var attributes = stimulus.CompletionData!.Value.GetProperty(TicketState.Attributes).Clone();
            TicketState.AddAttributeRevision(workflow, attributes);
            await context.CompleteActivityWithOutcomesAsync(ResubmitPort);
            return;
        }

        // Use the key exactly as configured, whatever casing the client sent. The action's rules may pick another route,
        // which leaves through its own port (see WorkflowDefinitionBuilder).
        var action = GetStage(context).Actions!.First(x => string.Equals(x.ActionKey, stimulus.ActionKey, StringComparison.OrdinalIgnoreCase));
        workflow.Output[TicketState.LastDecision] = action.ActionKey;
        await context.CompleteActivityWithOutcomesAsync(RuleEvaluator.ChooseRoute(action, TicketState.GetAttributes(workflow)).Port);
    }

    private static ActivityExecutionContext Owner(ExpressionExecutionContext context) =>
        context.GetActivityExecutionContext().ParentActivityExecutionContext!;

    // Elsa stores whatever name each participant carries when the task is created; without one the task shows only IDs.
    // The names come from the participant directory (Elsa Identity), looked up once per task.
    private static async Task<Dictionary<string, string?>> ResolveNamesAsync(ActivityExecutionContext context, IEnumerable<string> ids)
    {
        var people = ids.Distinct().Select(id => TicketState.User(id)).ToArray();
        var named = await context.GetRequiredService<IUserTaskParticipantDirectory>().ResolveDisplayNamesAsync(people, context.CancellationToken);
        return named.ToDictionary(p => p.Id, p => p.DisplayName);
    }

    private static ParticipantReference Person(ActivityExecutionContext owner, string id) =>
        TicketState.User(id, Core.Common.ConfigurationJson.Read<Dictionary<string, string?>>(owner.GetProperty<string>(NamesKey)!).GetValueOrDefault(id));

    private static ResolvedAssignment GetAssignment(ActivityExecutionContext owner) =>
        Core.Common.ConfigurationJson.Read<ResolvedAssignment>(owner.GetProperty<string>(AssignmentKey)!);

    private static StageDefinition GetStage(ActivityExecutionContext owner) =>
        Core.Common.ConfigurationJson.Read<WorkflowSetup>(owner.GetProperty<string>(SetupKey)!).FindStage(owner.GetProperty<string>(StageKeyKey)!)!;

    private static UserTaskActionDefinition[] GetButtons(ActivityExecutionContext owner) =>
        owner.GetProperty<bool>(CorrectionKey)
            ? [new(TaskActionKeys.Resubmit, "Resubmit")]
            : GetStage(owner).Actions!.Select(action => new UserTaskActionDefinition(action.ActionKey, action.DisplayLabel)).ToArray();

    private static string FormKey(ActivityExecutionContext owner) =>
        owner.GetProperty<bool>(CorrectionKey) ? TicketFormProvider.CorrectionFormKey : TicketFormProvider.ReviewFormKey(owner.GetProperty<string>(StageKeyKey)!);
}
