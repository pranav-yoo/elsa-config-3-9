using System.Text.RegularExpressions;
using FluentValidation;

namespace IlWorkflow.Core.WorkflowConfigurations.Validators;

/// <summary>
/// Checks that a workflow setup is complete and consistent before it is saved or published.
/// Each rule below is a small method with a clear name; read them top to bottom.
/// </summary>
public sealed partial class WorkflowConfigurationValidator : AbstractValidator<WorkflowSetup>
{
    public const string ApproverRole = "Approver";

    private readonly IApproverDirectory _users;

    public WorkflowConfigurationValidator(IApproverDirectory users)
    {
        _users = users;

        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Stages).NotEmpty().WithMessage("At least one stage is required.");
        RuleForEach(x => x.Stages).NotNull().WithMessage("Stages cannot be null.");

        // The rules below compare stages with each other, so they only run on a basic valid list.
        When(HasUsableStages, () =>
        {
            RuleFor(x => x).Custom(CheckStageKeys);
            RuleFor(x => x).Custom(CheckActions);
            RuleFor(x => x).Custom(CheckForks);
            RuleFor(x => x).CustomAsync(CheckAssignmentsAsync);
            RuleFor(x => x).CustomAsync(CheckSupervisorsAsync);
        });
    }

    private static bool HasUsableStages(WorkflowSetup setup) =>
        setup.Stages is { Length: > 0 } && setup.Stages.All(stage => stage is not null);

    private static void CheckStageKeys(WorkflowSetup setup, ValidationContext<WorkflowSetup> context)
    {
        foreach (var stage in setup.Stages)
        {
            if (stage.Key is null || !StageKeyPattern().IsMatch(stage.Key))
                context.AddFailure($"Stage key '{stage.Key}' must start with a letter and use letters, digits or '_' (max 64).");
            if (string.IsNullOrWhiteSpace(stage.Title))
                context.AddFailure($"Stage '{stage.Key}' needs a title.");
        }

        var duplicates = setup.Stages.GroupBy(stage => stage.Key).Where(group => group.Count() > 1).Select(group => group.Key);
        foreach (var key in duplicates)
            context.AddFailure($"Stage key '{key}' is used more than once.");

        if (setup.FindStage(setup.StartStage) is null)
            context.AddFailure($"Start stage '{setup.StartStage}' does not exist.");
    }

    private static void CheckActions(WorkflowSetup setup, ValidationContext<WorkflowSetup> context)
    {
        foreach (var stage in setup.Stages)
        {
            if (stage.Actions is not { Length: > 0 } || stage.Actions.Any(action => action is null))
            {
                context.AddFailure($"Stage '{stage.Key}' needs at least one action in \"actions\".");
                continue;
            }

            if (stage.Actions.DistinctBy(action => action.Key, StringComparer.OrdinalIgnoreCase).Count() != stage.Actions.Length)
                context.AddFailure($"Stage '{stage.Key}' has duplicate action keys.");

            foreach (var action in stage.Actions)
            {
                if (action.Key is null || !ActionKeyPattern().IsMatch(action.Key))
                    context.AddFailure($"Action key '{action.Key}' in '{stage.Key}' must be UPPER_CASE letters, digits or '_' (max 40).");
                else if (action.Key == TaskActionKeys.Resubmit)
                    context.AddFailure($"'{TaskActionKeys.Resubmit}' is reserved for correction tasks.");

                if (action.DeniedMembers is { } denied && (denied.Any(string.IsNullOrWhiteSpace) || denied.Distinct().Count() != denied.Length))
                    context.AddFailure($"denied_members of action '{action.Key}' in '{stage.Key}' must be distinct, non-empty user IDs.");

                if (action.Destinations is not { Length: > 0 } || action.Destinations.Any(destination => !IsValidDestination(setup, destination)))
                    context.AddFailure($"Action '{action.Key}' in '{stage.Key}' needs at least one valid destination.");
                else if (action.Destinations.Distinct().Count() != action.Destinations.Length)
                    context.AddFailure($"Action '{action.Key}' in '{stage.Key}' lists a destination twice.");
                else if (action.Destinations.Length > 1 && action.Destinations.Any(destination => destination.Kind != DestinationKind.Stage))
                    context.AddFailure($"Action '{action.Key}' in '{stage.Key}' opens stages in parallel, so every destination must be a Stage.");
            }
        }
    }

    /// <summary>Stage and Correction need an existing stage; End needs none.</summary>
    private static bool IsValidDestination(WorkflowSetup setup, Destination? destination)
    {
        if (destination is null || !Enum.IsDefined(destination.Kind)) return false;
        return destination.Kind == DestinationKind.End
            ? string.IsNullOrEmpty(destination.StageKey)
            : destination.StageKey is not null && setup.FindStage(destination.StageKey) is not null;
    }

    /// <summary>
    /// An action with two or more destinations is a fork. Its target stages (branches) are single stages that lead to one
    /// common join stage (or End); the join stage says whether to wait for All branches or Any one. Branches and the join
    /// can only be reached through their fork.
    /// </summary>
    private static void CheckForks(WorkflowSetup setup, ValidationContext<WorkflowSetup> context)
    {
        var forks = setup.Stages.SelectMany(stage => ActionsOf(stage).Select(action => (Stage: stage, Action: action)))
            .Where(x => x.Action.Destinations is { Length: > 1 } && x.Action.Destinations.All(destination => IsValidDestination(setup, destination) && IsStage(destination))).ToList();
        var branches = new Dictionary<string, string>();   // branch key -> fork stage key
        var joins = new HashSet<string>();

        foreach (var (stage, action) in forks)
        {
            var join = SharedJoin(setup, action, out var error);
            foreach (var target in action.Destinations)
                if (!branches.TryAdd(target.StageKey!, stage.Key))
                    context.AddFailure($"Stage '{target.StageKey}' is a branch of more than one fork.");
            if (error is not null) context.AddFailure($"Fork '{action.Key}' in '{stage.Key}': {error}");
            else if (join is not null)
            {
                joins.Add(join);
                if (setup.FindStage(join)!.Join is null) context.AddFailure($"Stage '{join}' is where branches meet and needs \"join\": \"All\" or \"Any\".");
            }
        }

        foreach (var stage in setup.Stages.Where(stage => stage.Join is not null && !joins.Contains(stage.Key)))
            context.AddFailure($"Stage '{stage.Key}' sets \"join\" but no fork leads to it.");

        // Branch and join stages are entered only by their fork; a branch is never a fork itself.
        foreach (var stage in setup.Stages)
            foreach (var action in ActionsOf(stage))
                foreach (var destination in DestinationsOf(action).Where(destination => destination?.StageKey is not null))
                {
                    var target = destination.StageKey!;
                    var fromFork = forks.Any(f => f.Action == action) && branches.GetValueOrDefault(target) == stage.Key;
                    var branchToJoin = branches.ContainsKey(stage.Key) && joins.Contains(target) && destination.Kind == DestinationKind.Stage;
                    if ((branches.ContainsKey(target) || joins.Contains(target)) && !fromFork && !branchToJoin)
                        context.AddFailure($"Stage '{target}' can only be reached through its parallel fork (see '{stage.Key}').");
                }

        if (branches.ContainsKey(setup.StartStage) || joins.Contains(setup.StartStage))
            context.AddFailure("The start stage cannot be a parallel branch or join.");
    }

    private static bool IsStage(Destination destination) => destination.Kind == DestinationKind.Stage;

    // Other rules already report missing actions or destinations; these keep the fork rules from failing on them.
    private static IEnumerable<StageAction> ActionsOf(StageDefinition stage) => (stage.Actions ?? []).Where(action => action is not null);
    private static IEnumerable<Destination> DestinationsOf(StageAction action) => (action.Destinations ?? []).Where(destination => destination is not null);

    /// <summary>The one stage every branch of a fork leads to. Returns null and sets <paramref name="error"/> when there is none.</summary>
    private static string? SharedJoin(WorkflowSetup setup, StageAction fork, out string? error)
    {
        error = null;
        var joins = new HashSet<string>();
        foreach (var branch in fork.Destinations.Select(destination => setup.FindStage(destination.StageKey!)!))
        {
            var toStages = ActionsOf(branch).SelectMany(DestinationsOf).ToList();
            if (ActionsOf(branch).Any(action => DestinationsOf(action).Count() > 1) || toStages.Any(destination => destination.Kind == DestinationKind.Correction || !IsValidDestination(setup, destination)))
            {
                error = $"branch '{branch.Key}' can only go to the join stage or End.";
                return null;
            }
            var targets = toStages.Where(IsStage).Select(destination => destination.StageKey!).Distinct().ToList();
            if (targets.Count != 1)
            {
                error = $"branch '{branch.Key}' must lead to exactly one join stage.";
                return null;
            }
            joins.Add(targets[0]);
        }

        if (joins.Count == 1) return joins.Single();
        error = "all branches must lead to the same join stage.";
        return null;
    }

    private async Task CheckAssignmentsAsync(WorkflowSetup setup, ValidationContext<WorkflowSetup> context, CancellationToken ct)
    {
        foreach (var stage in setup.Stages)
        {
            var assignment = stage.Assignment;
            if (assignment?.Members is null || !Enum.IsDefined(assignment.Policy))
            {
                context.AddFailure($"Stage '{stage.Key}' needs an assignment policy and a members array.");
                continue;
            }

            if (assignment.Members.Distinct().Count() != assignment.Members.Length)
                context.AddFailure($"Stage '{stage.Key}' lists a member more than once.");

            foreach (var member in assignment.Members)
                if (string.IsNullOrWhiteSpace(member) || !await _users.HasRoleAsync(member, ApproverRole, ct))
                    context.AddFailure($"Member '{member}' of '{stage.Key}' is unknown or lacks the {ApproverRole} role.");

            if (assignment.Policy == AssignmentPolicy.Specific && assignment.Members.Length != 1)
                context.AddFailure($"Specific assignment in '{stage.Key}' needs exactly one member.");
            if (assignment.Policy is AssignmentPolicy.RoundRobin or AssignmentPolicy.LeastLoaded && assignment.Members.Length < 2)
                context.AddFailure($"{assignment.Policy} assignment in '{stage.Key}' needs at least two members.");
        }
    }

    private async Task CheckSupervisorsAsync(WorkflowSetup setup, ValidationContext<WorkflowSetup> context, CancellationToken ct)
    {
        var supervisors = setup.Supervisors ?? [];
        if (supervisors.Distinct().Count() != supervisors.Length)
            context.AddFailure("A supervisor is listed more than once.");
        foreach (var supervisor in supervisors)
            if (string.IsNullOrWhiteSpace(supervisor) || !await _users.HasRoleAsync(supervisor, WorkflowSetup.SupervisorRole, ct))
                context.AddFailure($"Supervisor '{supervisor}' is unknown or lacks the {WorkflowSetup.SupervisorRole} role.");
    }

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_]{0,63}$")]
    private static partial Regex StageKeyPattern();

    [GeneratedRegex("^[A-Z][A-Z0-9_]{0,39}$")]
    private static partial Regex ActionKeyPattern();
}
