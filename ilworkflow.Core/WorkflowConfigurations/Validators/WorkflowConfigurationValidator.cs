using System.Text.Json;
using FluentValidation;

namespace IlWorkflow.Core.WorkflowConfigurations.Validators;

/// <summary>
/// Checks that a workflow setup is complete and consistent before it is saved or published.
/// Each rule below is a small method with a clear name; read them top to bottom.
/// </summary>
public sealed class WorkflowConfigurationValidator : AbstractValidator<WorkflowSetup>
{
    public const string ApproverRole = "Approver";
    private const int MaxRuleConditions = 20;

    private readonly IApproverDirectory _users;

    public WorkflowConfigurationValidator(IApproverDirectory users)
    {
        _users = users;

        RuleFor(x => x.Stages).NotEmpty().WithMessage("At least one stage is required.");
        RuleForEach(x => x.Stages).NotNull().WithMessage("Stages cannot be null.");

        // The rules below compare stages with each other, so they only run on a basic valid list.
        When(HasUsableStages, () =>
        {
            RuleFor(x => x).Custom(CheckAttributes);
            RuleFor(x => x).Custom(CheckStages);
            RuleFor(x => x).Custom(CheckActions);
            RuleFor(x => x).Custom(CheckForks);
            RuleFor(x => x).CustomAsync(CheckAssignmentsAsync);
            RuleFor(x => x).CustomAsync(CheckSupervisorsAsync);
        });
    }

    /// <summary>"policy must be one of: Bucket, Specific, ..." for a missing or unknown enum value.</summary>
    public static string MustBeOneOf<T>(string field) where T : struct, Enum => $"{field} must be one of: {string.Join(", ", Enum.GetNames<T>())}.";

    private static bool HasUsableStages(WorkflowSetup setup) =>
        setup.Stages is { Length: > 0 } && setup.Stages.All(stage => stage is not null);

    private static void CheckStages(WorkflowSetup setup, ValidationContext<WorkflowSetup> context)
    {
        foreach (var stage in setup.Stages)
        {
            if (!ValidationPatterns.StageKey.IsMatch(stage.StageKey))
                context.AddFailure(ValidationPatterns.StageKey.Error($"Stage key '{stage.StageKey}'"));
            if (string.IsNullOrWhiteSpace(stage.StageTitle) || stage.StageTitle.Length > 200)
                context.AddFailure($"Stage '{stage.StageKey}' needs a stage_title (max 200 characters).");
            if (stage.StageDescription is { Length: > 2000 })
                context.AddFailure($"stage_description of '{stage.StageKey}' can have at most 2000 characters.");
            if (stage.Join is { } join && !Enum.IsDefined(join))
                context.AddFailure($"Stage '{stage.StageKey}': {MustBeOneOf<JoinMode>("join")}");
        }

        var duplicates = setup.Stages.GroupBy(stage => stage.StageKey).Where(group => group.Count() > 1).Select(group => group.Key);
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
                context.AddFailure($"Stage '{stage.StageKey}' needs at least one action in \"actions\".");
                continue;
            }

            if (stage.Actions.DistinctBy(action => action.ActionKey, StringComparer.OrdinalIgnoreCase).Count() != stage.Actions.Length)
                context.AddFailure($"Stage '{stage.StageKey}' has duplicate action keys.");

            foreach (var action in stage.Actions)
            {
                var where = $"Action '{action.ActionKey}' in '{stage.StageKey}'";
                if (!ValidationPatterns.ActionKey.IsMatch(action.ActionKey))
                    context.AddFailure(ValidationPatterns.ActionKey.Error($"Action key '{action.ActionKey}' in '{stage.StageKey}'"));
                else if (action.ActionKey == TaskActionKeys.Resubmit)
                    context.AddFailure($"'{TaskActionKeys.Resubmit}' is reserved for correction tasks.");

                CheckRoute(setup, action, where, context);
                if (action.Rules is null) continue;
                if (action.Rules.Any(rule => rule is null))
                {
                    context.AddFailure($"{where} has an empty rule.");
                    continue;
                }
                for (var i = 0; i < action.Rules.Length; i++)
                {
                    CheckConditions(action.Rules[i].Conditions, Declared(setup), $"{where}, rule {i + 1}", context);
                    CheckRoute(setup, action.Rules[i], $"{where}, rule {i + 1}", context);
                }
            }
        }
    }

    /// <summary>Stage needs one or more existing stages, Correction exactly one, End none.</summary>
    private static void CheckRoute(WorkflowSetup setup, IRoute route, string where, ValidationContext<WorkflowSetup> context)
    {
        if (!Enum.IsDefined(route.Kind))
        {
            context.AddFailure($"{where}: {MustBeOneOf<DestinationKind>("kind")}");
            return;
        }

        var keys = route.StageKeys ?? [];
        if (route.Kind == DestinationKind.End)
        {
            if (keys.Length > 0) context.AddFailure($"{where}: kind End takes no stage_keys.");
            return;
        }

        if (keys.Length == 0 || (route.Kind == DestinationKind.Correction && keys.Length != 1))
            context.AddFailure($"{where}: kind {route.Kind} needs {(route.Kind == DestinationKind.Correction ? "exactly one stage key" : "one or more stage keys")} in stage_keys.");
        else if (keys.Any(key => key is null || setup.FindStage(key) is null))
            context.AddFailure($"{where}: stage_keys must name existing stages.");
        else if (keys.Distinct().Count() != keys.Length)
            context.AddFailure($"{where} lists a stage twice.");
    }

    private static bool IsValidRoute(WorkflowSetup setup, IRoute route) => Enum.IsDefined(route.Kind) && (route.Kind == DestinationKind.End
        ? route.StageKeys is not { Length: > 0 }
        : route.StageKeys is { Length: > 0 } keys && (route.Kind == DestinationKind.Stage || keys.Length == 1)
          && keys.All(key => key is not null && setup.FindStage(key) is not null) && keys.Distinct().Count() == keys.Length);

    /// <summary>Unique keys (same format as stage keys), a known type, and choices only (and always) for Choice.</summary>
    private static void CheckAttributes(WorkflowSetup setup, ValidationContext<WorkflowSetup> context)
    {
        var attributes = setup.Attributes ?? [];
        if (attributes.Any(attribute => attribute is null))
        {
            context.AddFailure("attributes cannot contain null.");
            return;
        }
        foreach (var key in attributes.GroupBy(attribute => attribute.Key).Where(group => group.Count() > 1).Select(group => group.Key))
            context.AddFailure($"Attribute '{key}' is declared more than once.");
        foreach (var attribute in attributes)
        {
            if (!ValidationPatterns.StageKey.IsMatch(attribute.Key))
                context.AddFailure(ValidationPatterns.StageKey.Error($"Attribute key '{attribute.Key}'"));
            if (!Enum.IsDefined(attribute.Type))
                context.AddFailure($"Attribute '{attribute.Key}': {MustBeOneOf<AttributeType>("type")}");
            var choices = attribute.Choices ?? [];
            if (attribute.Type == AttributeType.Choice && (choices.Length == 0 || choices.Any(string.IsNullOrWhiteSpace) || choices.Distinct().Count() != choices.Length))
                context.AddFailure($"Choice attribute '{attribute.Key}' needs distinct, non-empty choices.");
            else if (attribute.Type != AttributeType.Choice && attribute.Choices is not null)
                context.AddFailure($"Attribute '{attribute.Key}': choices are only for type Choice.");
        }
    }

    private static Dictionary<string, AttributeDefinition> Declared(WorkflowSetup setup) =>
        (setup.Attributes ?? []).Where(attribute => attribute?.Key is not null).DistinctBy(attribute => attribute.Key).ToDictionary(attribute => attribute.Key);

    /// <summary>Each condition tests a declared attribute with a value of its type; ordered operators need a Number or Date.</summary>
    private static void CheckConditions(Condition[]? conditions, Dictionary<string, AttributeDefinition> declared, string where,
        ValidationContext<WorkflowSetup> context)
    {
        if (conditions is not { Length: > 0 } || conditions.Any(condition => condition is null))
        {
            context.AddFailure($"{where} needs at least one condition in \"conditions\".");
            return;
        }
        if (conditions.Length > MaxRuleConditions)
            context.AddFailure($"{where} can have at most {MaxRuleConditions} conditions.");

        foreach (var condition in conditions)
        {
            if (!Enum.IsDefined(condition.Operator))
                context.AddFailure($"{where}: {MustBeOneOf<ConditionOperator>("operator")}");
            if (condition.Attribute is null || !declared.TryGetValue(condition.Attribute, out var field))
                context.AddFailure($"{where}: attribute '{condition.Attribute}' is not declared in \"attributes\".");
            else if (!TicketAttributesValidator.HasType(field, condition.Value))
                context.AddFailure($"{where}: the value for '{field.Key}' must be {TicketAttributesValidator.Describe(field)}.");
            else if (condition.Operator is not (ConditionOperator.Equals or ConditionOperator.NotEquals) && field.Type is not (AttributeType.Number or AttributeType.Date))
                context.AddFailure($"{where}: {condition.Operator} needs a Number or Date attribute; '{field.Key}' is {field.Type}.");
            if (condition.OrGroup < 0)
                context.AddFailure($"{where}: or_group must be 0 (none) or a positive number.");
        }
    }

    /// <summary>
    /// A route with two or more stage keys is a fork. Its target stages (branches) are single stages that lead to one
    /// common join stage (or End); the join stage says whether to wait for All branches or Any one. Branches and the join
    /// can only be reached through their fork. Example: A --SEND--> (Q, R) --APPROVE--> J (join: All).
    /// </summary>
    private static void CheckForks(WorkflowSetup setup, ValidationContext<WorkflowSetup> context)
    {
        // Fork routes (an action's own route or a rule's) whose stages are all valid; other rules report broken routes.
        var forks = RoutesOf(setup).Where(x => x.Route.IsFork() && IsValidRoute(setup, x.Route)).ToList();

        var (branches, joins) = CheckForkShapes(setup, forks, context);
        CheckJoinSettings(setup, joins, context);
        CheckOnlyReachableThroughFork(setup, forks, branches, joins, context);

        if (branches.ContainsKey(setup.StartStage) || joins.Contains(setup.StartStage))
            context.AddFailure("The start stage cannot be a parallel branch or join.");
    }

    /// <summary>
    /// Each branch belongs to one fork, and all branches of a fork lead to one join stage that sets "join".
    /// Returns every branch (branch key -> fork stage key) and every join stage.
    /// </summary>
    private static (Dictionary<string, string> Branches, HashSet<string> Joins) CheckForkShapes(
        WorkflowSetup setup, List<(StageDefinition Stage, StageAction Action, IRoute Route)> forks, ValidationContext<WorkflowSetup> context)
    {
        var branches = new Dictionary<string, string>();
        var joins = new HashSet<string>();
        foreach (var (stage, action, route) in forks)
        {
            var join = SharedJoin(setup, route, out var error);
            foreach (var target in route.StageKeys!)
                if (!branches.TryAdd(target, stage.StageKey))
                    context.AddFailure($"Stage '{target}' is a branch of more than one fork.");

            if (error is not null)
                context.AddFailure($"Fork '{action.ActionKey}' in '{stage.StageKey}': {error}");
            else if (join is not null)
            {
                joins.Add(join);
                if (setup.FindStage(join)!.Join is null)
                    context.AddFailure($"Stage '{join}' is where branches meet and needs \"join\": \"All\" or \"Any\".");
            }
        }
        return (branches, joins);
    }

    /// <summary>"join" only makes sense on a stage that a fork's branches lead to.</summary>
    private static void CheckJoinSettings(WorkflowSetup setup, HashSet<string> joins, ValidationContext<WorkflowSetup> context)
    {
        foreach (var stage in setup.Stages.Where(stage => stage.Join is not null && !joins.Contains(stage.StageKey)))
            context.AddFailure($"Stage '{stage.StageKey}' sets \"join\" but no fork leads to it.");
    }

    /// <summary>
    /// A branch may only be entered by its own fork, and a join only from one of the branches. Any other route that
    /// points at a branch or join is an error (it would open that stage outside the parallel group).
    /// </summary>
    private static void CheckOnlyReachableThroughFork(WorkflowSetup setup, List<(StageDefinition Stage, StageAction Action, IRoute Route)> forks,
        Dictionary<string, string> branches, HashSet<string> joins, ValidationContext<WorkflowSetup> context)
    {
        foreach (var (stage, _, route) in RoutesOf(setup))
            foreach (var target in (route.StageKeys ?? []).Where(key => key is not null))
            {
                if (!branches.ContainsKey(target) && !joins.Contains(target)) continue;

                var forkOpensItsBranch = forks.Any(fork => ReferenceEquals(fork.Route, route)) && branches.GetValueOrDefault(target) == stage.StageKey;
                var branchMovesToJoin = branches.ContainsKey(stage.StageKey) && joins.Contains(target) && route.Kind == DestinationKind.Stage;
                if (!forkOpensItsBranch && !branchMovesToJoin)
                    context.AddFailure($"Stage '{target}' can only be reached through its parallel fork (see '{stage.StageKey}').");
            }
    }

    /// <summary>The one stage every branch of a fork leads to. Returns null and sets <paramref name="error"/> when there is none.</summary>
    private static string? SharedJoin(WorkflowSetup setup, IRoute fork, out string? error)
    {
        error = null;
        var joins = new HashSet<string>();
        foreach (var branch in fork.StageKeys!.Select(key => setup.FindStage(key)!))
        {
            var routes = ActionsOf(branch).SelectMany(action => action.Routes.Select(x => x.Route)).ToList();
            if (routes.Any(route => route.IsFork() || route.Kind == DestinationKind.Correction || !IsValidRoute(setup, route)))
            {
                error = $"branch '{branch.StageKey}' can only go to the join stage or End.";
                return null;
            }
            var targets = routes.Where(route => route.Kind == DestinationKind.Stage).Select(route => route.Target()!).Distinct().ToList();
            if (targets.Count != 1)
            {
                error = $"branch '{branch.StageKey}' must lead to exactly one join stage.";
                return null;
            }
            joins.Add(targets[0]);
        }

        if (joins.Count == 1) return joins.Single();
        error = "all branches must lead to the same join stage.";
        return null;
    }

    // Other rules already report missing actions or rules; these keep the fork rules from failing on them.
    private static IEnumerable<StageAction> ActionsOf(StageDefinition stage) => (stage.Actions ?? []).Where(action => action is not null);

    private static IEnumerable<(StageDefinition Stage, StageAction Action, IRoute Route)> RoutesOf(WorkflowSetup setup) =>
        from stage in setup.Stages
        from action in ActionsOf(stage)
        from route in new IRoute[] { action }.Concat((action.Rules ?? []).Where(rule => rule is not null))
        select (stage, action, route);

    private async Task CheckAssignmentsAsync(WorkflowSetup setup, ValidationContext<WorkflowSetup> context, CancellationToken ct)
    {
        foreach (var stage in setup.Stages)
        {
            var assignment = stage.Assignment;
            if (assignment is null || !Enum.IsDefined(assignment.Policy))
            {
                context.AddFailure($"Stage '{stage.StageKey}': {MustBeOneOf<AssignmentPolicy>("assignment.policy")}");
                continue;
            }
            if (assignment.Members is null)
            {
                context.AddFailure($"Stage '{stage.StageKey}' needs an assignment members array.");
                continue;
            }

            if (assignment.Members.Distinct().Count() != assignment.Members.Length)
                context.AddFailure($"Stage '{stage.StageKey}' lists a member more than once.");

            foreach (var member in assignment.Members)
                if (string.IsNullOrWhiteSpace(member) || !await _users.HasRoleAsync(member, ApproverRole, ct))
                    context.AddFailure($"Member '{member}' of '{stage.StageKey}' is unknown or lacks the {ApproverRole} role.");

            var hasRules = assignment.Rules is { Length: > 0 };
            if (hasRules && assignment.Policy != AssignmentPolicy.Specific)
                context.AddFailure($"Assignment rules in '{stage.StageKey}' need policy Specific.");
            if (assignment.Policy == AssignmentPolicy.Specific && !hasRules && assignment.Members.Length != 1)
                context.AddFailure($"Specific assignment in '{stage.StageKey}' needs exactly one member (or rules, with the members as the fallback pool).");
            if (assignment.Policy == AssignmentPolicy.Specific && hasRules && assignment.Members.Length == 0)
                context.AddFailure($"Specific assignment with rules in '{stage.StageKey}' needs at least one member for when no rule matches.");
            if (assignment.Policy is AssignmentPolicy.RoundRobin or AssignmentPolicy.BestAvailable && assignment.Members.Length < 2)
                context.AddFailure($"{assignment.Policy} assignment in '{stage.StageKey}' needs at least two members.");

            for (var i = 0; i < (assignment.Rules?.Length ?? 0); i++)
            {
                var rule = assignment.Rules![i];
                var where = $"Assignment rule {i + 1} in '{stage.StageKey}'";
                if (rule is null) { context.AddFailure($"{where} is empty."); continue; }
                CheckConditions(rule.Conditions, Declared(setup), where, context);
                if (string.IsNullOrWhiteSpace(rule.AssignTo) || !await _users.HasRoleAsync(rule.AssignTo, ApproverRole, ct))
                    context.AddFailure($"{where}: assign_to '{rule.AssignTo}' is unknown or lacks the {ApproverRole} role.");
            }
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
}
