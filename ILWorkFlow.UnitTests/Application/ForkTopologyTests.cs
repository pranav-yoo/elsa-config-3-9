using static ILWorkFlow.UnitTests.SetupFactory;

namespace ILWorkFlow.UnitTests.Application;

public class ForkTopologyTests
{
    private static WorkflowSetup ForkSetup(string joinOfR = "J") => new("A",
    [
        Stage("A", ["alice"], [Fork("SEND", "Q", "R")]),
        Stage("Q", ["quinn"], [Action("APPROVE", DestinationKind.Stage, "J"), Action("REJECT", DestinationKind.End)]),
        Stage("R", ["bob"], [Action("APPROVE", DestinationKind.Stage, joinOfR)]),
        Stage("J", ["pia"], [Action("APPROVE", DestinationKind.End)], join: JoinMode.All),
        Stage("K", ["pia"], [Action("APPROVE", DestinationKind.End)])
    ]);

    [Fact]
    public void Branches_and_their_join_are_found_once()
    {
        var setup = ForkSetup();
        Assert.Equal(["Q", "R"], ForkTopology.BranchStages(setup).Order());
        Assert.Equal("J", ForkTopology.JoinOf(setup, ForkTopology.Forks(setup).Single().Route, out var error));
        Assert.Null(error);
    }

    [Fact]
    public void Branches_that_lead_to_different_stages_have_no_join()
    {
        var setup = ForkSetup(joinOfR: "K");
        Assert.Null(ForkTopology.JoinOf(setup, ForkTopology.Forks(setup).Single().Route, out var error));
        Assert.Equal("all branches must lead to the same join stage.", error);
    }
}
