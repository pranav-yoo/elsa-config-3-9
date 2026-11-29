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
            var branchStages = setup.Stages.SelectMany(stage => stage.Actions!).Where(action => action.IsFork)
                .SelectMany(action => action.Destinations).Select(destination => destination.StageKey).ToHashSet();
            foreach (var stage in setup.Stages.Where(stage => !branchStages.Contains(stage.Key))) AddStage(stage);

            return ConfigurationJson.Write(new
            {
                id = "ticket_graph", type = "Elsa.Flowchart", version = 1, start = StartNode,
                activities = _activities, connections = _connections
            });
        }

        /// <summary>
        /// A review node with one outgoing connection per button, named after the button key. A button with several
        /// destinations opens them in parallel through a <c>ParallelReview</c> node. Branch stages exist only inside that node.
        /// </summary>
        private void AddStage(StageDefinition stage)
        {
            _activities.Add(Review(StageNode(stage.Key), stage.Key));
            foreach (var action in stage.Actions!)
            {
                if (action.IsFork) AddFork(stage, action);
                else Connect(StageNode(stage.Key), action.Key, Target(action.Destinations[0], stage.Key));
            }
        }

        private void AddFork(StageDefinition stage, StageAction action)
        {
            var fork = $"fork_{stage.Key}_{action.Key}";
            var branches = action.Destinations.Select(destination => setup.FindStage(destination.StageKey!)!).ToList();
            // Every branch leads to the same join stage, which says whether to wait for All branches or Any one.
            var join = branches[0].Actions!.SelectMany(a => a.Destinations).First(destination => destination.Kind == DestinationKind.Stage).StageKey!;
            _activities.Add(new
            {
                id = fork, type = "Tickets.ParallelReview", version = 1,
                configurationJson = Literal(_snapshot), join = Literal(setup.FindStage(join)!.Join.ToString()!),
                branches = branches.Select(branch => Review($"{fork}_{branch.Key}", branch.Key)).ToArray()
            });
            Connect(StageNode(stage.Key), action.Key, fork);
            Connect(fork, ParallelReview.Continue, StageNode(join));
            Connect(fork, ParallelReview.End, EndNode);
        }

        /// <summary>The node a destination points to. Correction nodes are created on first use.</summary>
        private string Target(Destination destination, string fromStage) => destination.Kind switch
        {
            DestinationKind.End => EndNode,
            DestinationKind.Stage => StageNode(destination.StageKey!),
            DestinationKind.Correction => CorrectionNode(fromStage, destination.StageKey!),
            _ => throw new ArgumentOutOfRangeException(nameof(destination))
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
