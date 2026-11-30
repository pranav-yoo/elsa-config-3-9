using System.Security.Claims;
using System.Text.Json;
using Elsa.UserTasks.Models;
using IlWorkflow.Infrastructure.Workflows;
using Microsoft.AspNetCore.Http;
using static IlWorkflow.UnitTests.SetupFactory;

namespace IlWorkflow.UnitTests.Infrastructure;

public class TicketFormProviderTests
{
    private static readonly JsonElement NoData = JsonSerializer.SerializeToElement(new { });

    private static Task<UserTaskFormValidationResult> CompleteAsync(string? signedInUser, string actionKey)
    {
        StageAction[] actions = [new("APPROVE", null, [new(DestinationKind.End)], false, ["bob"]), Action("REJECT", DestinationKind.End)];
        var setup = new WorkflowSetup("Policy", "A", [Stage("A", ["alice", "bob"], actions)]);
        var context = new DefaultHttpContext();
        if (signedInUser is not null) context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", signedInUser)], "test"));
        var form = new ResolvedUserTaskForm(new UserTaskFormReference(TicketFormProvider.ProviderName, TicketFormProvider.ReviewFormKey("A"),
            ConfigurationJson.Write(setup)), "1", new Dictionary<string, object?>());
        return new TicketFormProvider(new HttpContextAccessor { HttpContext = context }).ValidateAndNormalizeAsync(form, actionKey, NoData);
    }

    [Fact]
    public async Task A_denied_member_cannot_press_the_action() =>
        await Assert.ThrowsAsync<ApiException>(() => CompleteAsync("bob", "APPROVE"));

    [Fact]
    public async Task A_denied_member_can_press_the_other_actions() => Assert.True((await CompleteAsync("bob", "REJECT")).Succeeded);

    [Fact]
    public async Task Other_members_can_press_the_action() => Assert.True((await CompleteAsync("alice", "APPROVE")).Succeeded);

    [Fact]
    public async Task System_completions_without_a_signed_in_user_are_not_checked() => Assert.True((await CompleteAsync(null, "APPROVE")).Succeeded);

    [Fact]
    public async Task The_user_is_also_found_by_the_name_identifier_claim()
    {
        var setup = new WorkflowSetup("Policy", "A", [Stage("A", ["bob"], [new("APPROVE", null, [new(DestinationKind.End)], false, ["bob"])])]);
        var context = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "bob")], "test")) };
        var form = new ResolvedUserTaskForm(new UserTaskFormReference(TicketFormProvider.ProviderName, TicketFormProvider.ReviewFormKey("A"),
            ConfigurationJson.Write(setup)), "1", new Dictionary<string, object?>());
        await Assert.ThrowsAsync<ApiException>(() => new TicketFormProvider(new HttpContextAccessor { HttpContext = context }).ValidateAndNormalizeAsync(form, "APPROVE", NoData, TestContext.Current.CancellationToken));
    }
}
