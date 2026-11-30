using System.Text.Json;
using Elsa.UserTasks.Models;
using IlWorkflow.Infrastructure.Workflows;
using static IlWorkflow.UnitTests.SetupFactory;

namespace IlWorkflow.UnitTests.Infrastructure;

public class TicketFormProviderTests
{
    private static Task<UserTaskFormValidationResult> CompleteAsync(string actionKey, object data)
    {
        var setup = new WorkflowSetup("A", [Stage("A", ["alice"], [Action("APPROVE", DestinationKind.End), Action("REJECT", DestinationKind.End, reason: true)])]);
        var form = new ResolvedUserTaskForm(new UserTaskFormReference(TicketFormProvider.ProviderName, TicketFormProvider.ReviewFormKey("A"),
            ConfigurationJson.Write(setup)), "1", new Dictionary<string, object?>());
        return new TicketFormProvider().ValidateAndNormalizeAsync(form, actionKey, JsonSerializer.SerializeToElement(data), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task The_stage_rules_of_the_task_snapshot_are_applied() =>
        Assert.False((await CompleteAsync("REJECT", new { })).Succeeded);

    [Fact]
    public async Task A_valid_decision_passes() => Assert.True((await CompleteAsync("REJECT", new { reason = "no" })).Succeeded);
}
