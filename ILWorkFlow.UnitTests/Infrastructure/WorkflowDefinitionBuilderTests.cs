using System.Text.Json;
using ILWorkFlow.Infrastructure.Workflows;
using static ILWorkFlow.UnitTests.SetupFactory;

namespace ILWorkFlow.UnitTests.Infrastructure;

public class WorkflowDefinitionBuilderTests
{
    /// <summary>The generated flowchart as "from:port -> to" strings, plus the node IDs and types.</summary>
    private sealed record Graph(string[] Connections, Dictionary<string, string> Nodes);

    private static Graph Build(WorkflowSetup setup)
    {
        using var json = JsonDocument.Parse(new WorkflowDefinitionBuilder().Build(setup));
        var root = json.RootElement;
        var connections = root.GetProperty("connections").EnumerateArray().Select(c =>
            $"{c.GetProperty("source").GetProperty("activity").GetString()}:{c.GetProperty("source").GetProperty("port").GetString()} -> {c.GetProperty("target").GetProperty("activity").GetString()}").ToArray();
        var nodes = root.GetProperty("activities").EnumerateArray().ToDictionary(a => a.GetProperty("id").GetString()!, a => a.GetProperty("type").GetString()!);
        return new(connections, nodes);
    }

    [Fact]
    public void Each_action_key_is_a_port_wired_to_its_destination()
    {
        var graph = Build(TwoStages());
        Assert.Contains("initialize:Done -> stage_A", graph.Connections);
        Assert.Contains("stage_A:APPROVE -> stage_B", graph.Connections);
        Assert.Contains("stage_B:APPROVE -> end", graph.Connections);
        Assert.Contains("stage_B:REJECT -> end", graph.Connections);
    }

    [Fact]
    public void A_correction_destination_adds_a_node_that_returns_to_the_stage()
    {
        var graph = Build(TwoStages());
        Assert.Contains("stage_A:REJECT -> correction_A_A", graph.Connections);
        Assert.Contains("correction_A_A:Resubmit -> stage_A", graph.Connections);
        Assert.Equal("Tickets.TicketReview", graph.Nodes["correction_A_A"]);
    }

    [Fact]
    public void Two_actions_with_the_same_correction_share_one_node()
    {
        var setup = new WorkflowSetup("A", [Stage("A", ["alice"],
        [
            Action("REJECT", DestinationKind.Correction, "A"), Action("RETURN", DestinationKind.Correction, "A"), Action("APPROVE", DestinationKind.End)
        ])]);
        var graph = Build(setup);
        Assert.Single(graph.Nodes.Keys, id => id.StartsWith("correction_"));
    }

    [Fact]
    public void Custom_actions_work_like_any_other()
    {
        var setup = new WorkflowSetup("A",
        [
            Stage("A", ["alice"], [Action("REFER_UW", DestinationKind.Stage, "B"), Action("APPROVE", DestinationKind.End)]),
            Stage("B", ["bob"], [Action("APPROVE", DestinationKind.End)])
        ]);
        Assert.Contains("stage_A:REFER_UW -> stage_B", Build(setup).Connections);
    }

    [Fact]
    public void A_fork_becomes_one_node_holding_its_branches()
    {
        var branch = new[] { Action("APPROVE", DestinationKind.Stage, "J"), Action("REJECT", DestinationKind.End, reason: true) };
        var setup = new WorkflowSetup("A",
        [
            Stage("A", ["alice"], [Fork("SEND", "Q", "R")]), Stage("Q", ["quinn"], branch), Stage("R", ["bob"], branch),
            Stage("J", ["pia"], [Action("APPROVE", DestinationKind.End)], join: JoinMode.Any)
        ]);
        var graph = Build(setup);
        Assert.Equal("Tickets.ParallelReview", graph.Nodes["fork_A_SEND"]);
        Assert.DoesNotContain("stage_Q", graph.Nodes.Keys);
        Assert.DoesNotContain("stage_R", graph.Nodes.Keys);
        Assert.Contains("stage_A:SEND -> fork_A_SEND", graph.Connections);
        Assert.Contains("fork_A_SEND:Continue -> stage_J", graph.Connections);
        Assert.Contains("fork_A_SEND:End -> end", graph.Connections);
    }

    [Fact]
    public void The_graph_has_no_javascript_decisions()
    {
        var json = new WorkflowDefinitionBuilder().Build(TwoStages());
        Assert.DoesNotContain("JavaScript", json);
        Assert.DoesNotContain("FlowDecision", json);
    }

    [Fact]
    public void Every_review_node_embeds_the_setup_it_was_built_from()
    {
        var json = new WorkflowDefinitionBuilder().Build(TwoStages());
        Assert.Contains("\"configurationJson\"", json);
        Assert.Contains("A review", json); // the stage title, from the embedded setup
    }

    [Fact]
    public void Each_action_rule_gets_its_own_port()
    {
        var rule = new RouteRule([When("amount", ConditionOperator.GreaterThan, 5000)], DestinationKind.Stage, ["C"]);
        var setup = new WorkflowSetup("A",
        [
            Stage("A", ["alice"], [Action("APPROVE", DestinationKind.Stage, "B", rules: [rule])]),
            Stage("B", ["bob"], [Action("APPROVE", DestinationKind.End)]), Stage("C", ["pia"], [Action("APPROVE", DestinationKind.End)])
        ]);
        var graph = Build(setup);
        Assert.Contains("stage_A:APPROVE -> stage_B", graph.Connections);
        Assert.Contains("stage_A:APPROVE:rule1 -> stage_C", graph.Connections);
    }
}
