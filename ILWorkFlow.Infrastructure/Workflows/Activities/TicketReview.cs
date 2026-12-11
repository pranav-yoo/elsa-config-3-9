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

namespace ILWorkFlow.Infrastructure.Workflows;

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

    // The task snapshot, saved on this activity's context in ExecuteAsync and read by the user task's inputs.
    private const string SnapshotKey = "snapshot";

    /// <summary>The setup snapshot this workflow version was built from (never the latest editable draft).</summary>
    [Input] public Input<string> ConfigurationJson { get; set; } = null!;
    [Input] public Input<string> StageKey { get; set; } = null!;
    /// <summary>True for a "correct and resubmit" task for the requester.</summary>
    [Input] public Input<bool> Correction { get; set; } = new(false);

    [JsonIgnore, Port("Review")] public UserTask Review { get; set; }

    public TicketReview()
    {
        // These lambdas run when Elsa creates the task, reading the snapshot ExecuteAsync saved on this TicketReview's context.
        Review = new UserTask
        {
            Id = "review",
            TaskType = new(ctx => Snapshot(ctx).TaskType),
            Title = new(ctx => Snapshot(ctx).Title),
            Summary = new(ctx => Snapshot(ctx).Summary),
            Reference = new(ctx => Owner(ctx).WorkflowExecutionContext.CorrelationId),
            Requester = new(ctx => Snapshot(ctx).Person(TicketState.GetRequester(Owner(ctx).WorkflowExecutionContext.Output))),
            // The groups' members may claim the task. Live: Elsa checks membership when someone opens their list or claims,
            // so a change to a group applies to open tasks too.
            CandidateGroups = new(ctx => Snapshot(ctx).Assignment.Groups.Select(Snapshot(ctx).Group).ToArray()),
            MembershipResolutionMode = new(UserTaskMembershipResolutionMode.Live),
            // The assignee (round robin, best available, or the requester of a correction) is also a candidate,
            // so a correction released by the requester stays theirs.
            Assignee = new(ctx => Snapshot(ctx).Assignment.Assignee is { } id ? Snapshot(ctx).Person(id) : null),
            CandidateUsers = new(ctx => Snapshot(ctx).Assignment.Assignee is { } id ? [Snapshot(ctx).Person(id)] : Array.Empty<ParticipantReference>()),
            // Observer and supervisor rights travel with the task (see TaskSnapshot.Tags and TaskAccessPolicy).
            Tags = new(ctx => Snapshot(ctx).Tags),
            TaskData = new(ctx => TicketState.GetAttributes(Owner(ctx).WorkflowExecutionContext.Output)),
            ActionDefinitions = new(ctx => Snapshot(ctx).Buttons),
            // The form's binding is the task snapshot: TicketFormProvider validates the decision against it.
            Form = new(ctx => new UserTaskFormReference(TicketFormProvider.ProviderName,
                Snapshot(ctx).Correction ? TicketFormProvider.CorrectionFormKey : TicketFormProvider.ReviewFormKey(Snapshot(ctx).StageKey),
                Owner(ctx).GetProperty<string>(SnapshotKey)))
        };
    }

    /// <summary>The snapshot of a TicketReview's task (also read by <see cref="ParallelReview"/> for its branches).</summary>
    public static TaskSnapshot ReadSnapshot(ActivityExecutionContext review) => TaskSnapshot.Read(review.GetProperty<string>(SnapshotKey)!);

    protected override async ValueTask ExecuteAsync(ActivityExecutionContext context)
    {
        var setup = Application.Common.ConfigurationJson.Read<WorkflowSetup>(ConfigurationJson.Get(context));
        var stage = setup.FindStage(StageKey.Get(context)) ?? throw new InvalidOperationException($"Unknown stage '{StageKey.Get(context)}'.");
        var correction = Correction.Get(context);
        var workflow = context.WorkflowExecutionContext;

        // A correction always goes back to the requester. A review goes to the stage's groups.
        var requester = TicketState.GetRequester(workflow.Output);
        var assignment = correction
            ? new ResolvedAssignment([], requester, false)
            : await context.GetRequiredService<AssignmentResolver>().ResolveAsync(stage.Assignment, TicketState.GetAttributes(workflow.Output),
                workflow.Workflow.Identity.DefinitionId, stage.StageKey, context.CancellationToken);
        var names = await ResolveNamesAsync(context,
            [TicketState.User(requester), .. assignment.Assignee is { } owner ? [TicketState.User(owner)] : Array.Empty<ParticipantReference>(),
             .. assignment.Groups.Select(group => TicketState.Group(group))]);

        context.SetProperty(SnapshotKey, new TaskSnapshot(setup, stage.StageKey, correction, assignment, names).Write());
        TicketState.SetStage(workflow.Output, stage.StageKey);

        await context.ScheduleActivityAsync(Review, OnReviewCompletedAsync);
    }

    private async ValueTask OnReviewCompletedAsync(ActivityCompletedContext completed)
    {
        var context = completed.TargetContext;
        var workflow = context.WorkflowExecutionContext;
        var stimulus = context.GetWorkflowInput<UserTaskStimulus>(UserTask.InputKey);
        var snapshot = ReadSnapshot(context);

        if (snapshot.Correction)
        {
            // TicketFormProvider has already checked the RESUBMIT data against the declared attributes.
            TicketState.AddAttributeRevision(workflow.Output, stimulus.CompletionData!.Value.GetProperty("attributes").Clone());
            await context.CompleteActivityWithOutcomesAsync(ResubmitPort);
            return;
        }

        // Record the key as configured, whatever casing the client sent. The action's rules may pick another route,
        // which leaves through its own port (see WorkflowDefinitionBuilder).
        var action = snapshot.Action(stimulus.ActionKey!);
        TicketState.SetDecision(workflow.Output, action.ActionKey);
        // An action from the workflow-instances API carries the instance's submitted attributes (already checked by
        // TicketFormProvider): route on them. A parallel fork reads them after this, in ParallelReview.
        if (stimulus.CompletionData is { ValueKind: JsonValueKind.Object } data && data.TryGetProperty("attributes", out var sent)
            && !JsonElement.DeepEquals(sent, TicketState.GetAttributes(workflow.Output)))
            TicketState.AddAttributeRevision(workflow.Output, sent.Clone());
        await context.CompleteActivityWithOutcomesAsync(RuleEvaluator.ChooseRoute(action, TicketState.GetAttributes(workflow.Output)).Port);
    }

    private static ActivityExecutionContext Owner(ExpressionExecutionContext context) =>
        context.GetActivityExecutionContext().ParentActivityExecutionContext!;

    private static TaskSnapshot Snapshot(ExpressionExecutionContext context) => ReadSnapshot(Owner(context));

    // Elsa stores whatever name each participant carries when the task is created; without one the task shows only IDs.
    // The names come from the participant directory (Elsa users and our groups), looked up once per task.
    private static async Task<Dictionary<string, string?>> ResolveNamesAsync(ActivityExecutionContext context, ParticipantReference[] participants)
    {
        var named = await context.GetRequiredService<IUserTaskParticipantDirectory>().ResolveDisplayNamesAsync(participants, context.CancellationToken);
        return named.DistinctBy(p => p.Id).ToDictionary(p => p.Id, p => p.DisplayName);
    }
}
