namespace ILWorkFlow.Infrastructure.Workflows.Rules;

/// <summary>
/// The shape of a setup's parallel forks: which routes are forks, which stages are their branches, and the one join stage
/// each fork's branches lead to. The validator reports what is wrong with it; the definition builder emits nodes from it.
/// Tolerates incomplete setups (null actions, rules or keys), because the validator calls it before other rules pass.
/// </summary>
public static class ForkTopology
{
    /// <summary>Every route of the setup: each action's own route, then its rules' routes.</summary>
    public static IEnumerable<(StageDefinition Stage, StageAction Action, IRoute Route)> Routes(WorkflowSetup setup) =>
        from stage in setup.Stages
        from action in ActionsOf(stage)
        from route in new IRoute[] { action }.Concat((action.Rules ?? []).Where(rule => rule is not null))
        select (stage, action, route);

    /// <summary>Fork routes whose stages all exist; broken routes are reported elsewhere.</summary>
    public static List<(StageDefinition Stage, StageAction Action, IRoute Route)> Forks(WorkflowSetup setup) =>
        Routes(setup).Where(x => x.Route.IsFork() && IsValidRoute(setup, x.Route)).ToList();

    /// <summary>Stages that are branches of some fork: they run inside the fork, never as stages of their own.</summary>
    public static HashSet<string> BranchStages(WorkflowSetup setup) =>
        Forks(setup).SelectMany(fork => fork.Route.StageKeys!).ToHashSet();

    /// <summary>Stage needs one or more existing stages, Correction exactly one, End none; no stage twice.</summary>
    public static bool IsValidRoute(WorkflowSetup setup, IRoute route) => Enum.IsDefined(route.Kind) && (route.Kind == DestinationKind.End
        ? route.StageKeys is not { Length: > 0 }
        : route.StageKeys is { Length: > 0 } keys && (route.Kind == DestinationKind.Stage || keys.Length == 1)
          && keys.All(key => key is not null && setup.FindStage(key) is not null) && keys.Distinct().Count() == keys.Length);

    /// <summary>The one stage every branch of <paramref name="fork"/> leads to. Null, with <paramref name="error"/> set, when there is none.</summary>
    public static string? JoinOf(WorkflowSetup setup, IRoute fork, out string? error)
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

    private static IEnumerable<StageAction> ActionsOf(StageDefinition stage) => (stage.Actions ?? []).Where(action => action is not null);
}
