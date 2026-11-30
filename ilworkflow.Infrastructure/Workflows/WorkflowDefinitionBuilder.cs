namespace IlWorkflow.Infrastructure.Workflows;

/// <summary>
/// Turns a <see cref="WorkflowSetup"/> into the JSON of a normal Elsa flowchart (activities + connections).
/// Elsa then runs, saves and resumes that flowchart; this project has no workflow engine of its own.
///
/// Example: stage A with buttons APPROVE → B and REJECT → correction becomes
/// <code>
///   initialize ──Done──► stage_A ──APPROVE──► stage_B
///                           └──REJECT──► correction_A ──Resubmit──► stage_A
/// </code>
/// An action rule gets a port of its own ("APPROVE:rule1"); <c>TicketReview</c> picks the port when the button is pressed.
/// </summary>
public sealed class WorkflowDefinitionBuilder
{
    private const string StartNode = "initialize";
    private const string EndNode = "end";

    public string Build(WorkflowSetup setup) => new Graph(setup).Build();

    /// <summary>Collects nodes and connections while walking the stages once.</summary>
    private sealed class Graph(WorkflowSetup setup)
    {
        private readonly List<object> _activities = [];
        private readonly List<object> _connections = [];
        // One correction node per (stage that sends back, stage to continue at after resubmit).
        private readonly Dictionary<(string From, string ResumeAt), string> _corrections = [];
        // The setup is embedded in each review node, so a running ticket never sees a later edit.
        private readonly string _snapshot = ConfigurationJson.Write(setup);

        public string Build()
        {
            _activities.Add(new { id = StartNode, type = "Tickets.InitializeTicket", version = 1 });
            _activities.Add(new { id = EndNode, type = "Elsa.End", version = 1 });
            Connect(StartNode, "Done", StageNode(setup.StartStage));

            // Branch stages of a fork live inside its ParallelReview node, so they get no flowchart node of their own.
            var branchStages = setup.Stages.SelectMany(stage => stage.Actions!).SelectMany(action => action.Routes)
                .Where(x => x.Route.IsFork()).SelectMany(x => x.Route.StageKeys!).ToHashSet();
            foreach (var stage in setup.Stages.Where(stage => !branchStages.Contains(stage.StageKey))) AddStage(stage);

            return ConfigurationJson.Write(new
            {
                id = "ticket_graph", type = "Elsa.Flowchart", version = 1, start = StartNode,
                activities = _activities, connections = _connections
            });
        }

        /// <summary>
        /// A review node with one outgoing connection per route (the button key, plus one per rule). A route with several
        /// stages opens them in parallel through a <c>ParallelReview</c> node. Branch stages exist only inside that node.
        /// </summary>
        private void AddStage(StageDefinition stage)
        {
            _activities.Add(Review(StageNode(stage.StageKey), stage.StageKey));
            foreach (var (route, port) in stage.Actions!.SelectMany(action => action.Routes))
            {
                if (route.IsFork()) AddFork(stage, route, port);
                else Connect(StageNode(stage.StageKey), port, Target(route, stage.StageKey));
            }
        }

        private void AddFork(StageDefinition stage, IRoute route, string port)
        {
            var fork = $"fork_{stage.StageKey}_{port.Replace(':', '_')}";
            var branches = route.StageKeys!.Select(key => setup.FindStage(key)!).ToList();
            // Every branch leads to the same join stage, which says whether to wait for All branches or Any one.
            var join = branches[0].Actions!.SelectMany(a => a.Routes).First(x => x.Route.Kind == DestinationKind.Stage).Route.Target()!;
            _activities.Add(new
            {
                id = fork, type = "Tickets.ParallelReview", version = 1,
                configurationJson = Literal(_snapshot), join = Literal(setup.FindStage(join)!.Join.ToString()!),
                branches = branches.Select(branch => Review($"{fork}_{branch.StageKey}", branch.StageKey)).ToArray()
            });
            Connect(StageNode(stage.StageKey), port, fork);
            Connect(fork, ParallelReview.Continue, StageNode(join));
            Connect(fork, ParallelReview.End, EndNode);
        }

        /// <summary>The node a single-target route points to. Correction nodes are created on first use.</summary>
        private string Target(IRoute route, string fromStage) => route.Kind switch
        {
            DestinationKind.End => EndNode,
            DestinationKind.Stage => StageNode(route.Target()!),
            DestinationKind.Correction => CorrectionNode(fromStage, route.Target()!),
            _ => throw new ArgumentOutOfRangeException(nameof(route))
        };

        private string CorrectionNode(string fromStage, string resumeAt)
        {
            if (_corrections.TryGetValue((fromStage, resumeAt), out var existing)) return existing;

            var id = $"correction_{fromStage}_{resumeAt}";
            _corrections[(fromStage, resumeAt)] = id;
            _activities.Add(Review(id, fromStage, correction: true));
            Connect(id, TicketReview.ResubmitPort, StageNode(resumeAt));
            return id;
        }

        private object Review(string id, string stageKey, bool correction = false) => new
        {
            id, type = "Tickets.TicketReview", version = 1,
            configurationJson = Literal(_snapshot), stageKey = Literal(stageKey), correction = Literal(correction, "Boolean")
        };

        private void Connect(string from, string port, string to) =>
            _connections.Add(new { source = new { activity = from, port }, target = new { activity = to, port = "In" } });

        private static string StageNode(string stageKey) => "stage_" + stageKey;

        /// <summary>A constant activity input in Elsa's JSON format.</summary>
        private static object Literal(object value, string type = "String") =>
            new { typeName = type, expression = new { type = "Literal", value } };
    }
}
