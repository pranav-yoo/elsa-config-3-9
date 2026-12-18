using System.Text.Json;
using Elsa.UserTasks.Models;
using ILWorkFlow.Infrastructure.Workflows;
using static ILWorkFlow.UnitTests.SetupFactory;

namespace ILWorkFlow.UnitTests.Infrastructure;

public class TicketFormProviderTests
{
    private static Task<UserTaskFormValidationResult> CompleteAsync(string actionKey, object data)
    {
        var setup = new WorkflowSetup("A", [Stage("A", ["alice"], [Action("APPROVE", DestinationKind.End), Action("REJECT", DestinationKind.End, reason: true)])]);
        var form = new ResolvedUserTaskForm(new UserTaskFormReference(TicketFormProvider.ProviderName, TicketFormProvider.ReviewFormKey("A"),
            Snapshot(setup, "A", correction: false)), "1", new Dictionary<string, object?>());
        return new TicketFormProvider().ValidateAndNormalizeAsync(form, actionKey, JsonSerializer.SerializeToElement(data), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task The_stage_rules_of_the_task_snapshot_are_applied_with_their_messages()
    {
        var error = await Assert.ThrowsAsync<FluentValidation.ValidationException>(() => CompleteAsync("REJECT", new { }));
        Assert.Contains(error.Errors, e => e.ErrorMessage == "REJECT requires a reason.");
    }

    [Fact]
    public async Task A_valid_decision_passes() => Assert.True((await CompleteAsync("REJECT", new { reason = "no" })).Succeeded);

    [Fact]
    public async Task A_task_whose_snapshot_lacks_its_stage_is_not_treated_as_a_correction()
    {
        // A task created before stage "key" was renamed to "stage_key": its snapshot has no stageKey.
        const string oldSnapshot = """{"startStage":"A","stages":[{"key":"A","title":"A","assignment":{"policy":"Bucket","members":["alice"]},"actions":[{"key":"APPROVE","destinations":[{"kind":"End"}]}]}]}""";
        var form = new ResolvedUserTaskForm(new UserTaskFormReference(TicketFormProvider.ProviderName, TicketFormProvider.ReviewFormKey("A"), oldSnapshot),
            "1", new Dictionary<string, object?>());
        var result = await new TicketFormProvider().ValidateAndNormalizeAsync(form, "APPROVE", JsonSerializer.SerializeToElement(new { }), TestContext.Current.CancellationToken);
        Assert.False(result.Succeeded);
        Assert.DoesNotContain(result.Errors!, e => e.Contains("RESUBMIT"));
        Assert.Contains(result.Errors!, e => e.Contains("older version"));
    }

    [Fact]
    public async Task A_correction_task_is_checked_against_the_declared_attributes()
    {
        var setup = TwoStages();
        var form = new ResolvedUserTaskForm(new UserTaskFormReference(TicketFormProvider.ProviderName, TicketFormProvider.CorrectionFormKey,
            Snapshot(setup, "A", correction: true)), "1", new Dictionary<string, object?>());
        var data = JsonSerializer.SerializeToElement(new { attributes = new { amount = "lots" } });
        var error = await Assert.ThrowsAsync<FluentValidation.ValidationException>(() =>
            new TicketFormProvider().ValidateAndNormalizeAsync(form, "RESUBMIT", data, TestContext.Current.CancellationToken));
        Assert.Contains(error.Errors, e => e.ErrorMessage == "'amount' must be a number.");
    }

    private static string Snapshot(WorkflowSetup setup, string stage, bool correction) =>
        new TaskSnapshot(setup, stage, correction, new ResolvedAssignment(["alice"], "alice", false), []).Write();
}
