using IlWorkflow.Infrastructure.Workflows;
using static IlWorkflow.UnitTests.SetupFactory;

namespace IlWorkflow.UnitTests.Infrastructure;

public class TaskSnapshotTests
{
    private static TaskSnapshot RoundTrip(bool correction, bool blocked = false) =>
        TaskSnapshot.Read(new TaskSnapshot(TwoStages(), "A", correction, new(["alice"], blocked ? null : "alice", blocked),
            new() { ["alice"] = "Alice A." }).Write());

    [Fact]
    public void A_review_task_reads_back_its_stage_buttons_and_names()
    {
        var snapshot = RoundTrip(correction: false);
        Assert.Equal("A review", snapshot.Title);
        Assert.Equal(["APPROVE", "REJECT"], snapshot.Buttons.Select(b => b.Key));
        Assert.Equal("Alice A.", snapshot.Person("alice").DisplayName);
        Assert.Equal("REJECT", snapshot.Action("reject").ActionKey); // keys match ignoring case
    }

    [Fact]
    public void A_correction_task_offers_only_resubmit()
    {
        var snapshot = RoundTrip(correction: true);
        Assert.Equal("Correct and resubmit: A review", snapshot.Title);
        Assert.Equal([TaskActionKeys.Resubmit], snapshot.Buttons.Select(b => b.Key));
        Assert.Equal(TicketReview.CorrectionTaskType, snapshot.TaskType);
    }

    [Fact]
    public void A_blocked_assignment_says_so_in_the_summary() =>
        Assert.StartsWith("Assignment blocked", RoundTrip(correction: false, blocked: true).Summary);
}
