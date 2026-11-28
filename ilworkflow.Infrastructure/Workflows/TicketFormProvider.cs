using System.Security.Claims;
using System.Text.Json;
using Elsa.UserTasks.Contracts;
using Elsa.UserTasks.Models;

namespace IlWorkflow.Infrastructure.Workflows;

/// <summary>
/// Elsa calls this provider for EVERY task completion (through /api/tasks or the native /elsa/api/user-tasks),
/// so the business rules in <see cref="TaskDecisionValidator"/> can never be skipped.
/// </summary>
public sealed class TicketFormProvider(IHttpContextAccessor http) : IUserTaskFormProvider
{
    public const string ProviderName = "configured-ticket";
    public const string CorrectionFormKey = "correction";
    private const string ReviewPrefix = "review:";

    /// <summary>Review tasks carry their stage in the form key, for example "review:B".</summary>
    public static string ReviewFormKey(string stageKey) => ReviewPrefix + stageKey;

    public string Name => ProviderName;

    public Task<ResolvedUserTaskForm?> ResolveAsync(UserTaskFormReference reference, CancellationToken cancellationToken = default)
    {
        UserTaskFormFieldDescriptor[] fields = reference.Key == CorrectionFormKey
            ? [new("attributes", "Attributes")]
            : [new("reason", "Reason"), new("comment", "Comment")];
        return Task.FromResult<ResolvedUserTaskForm?>(new(reference, "1", new Dictionary<string, object?>()) { Fields = fields });
    }

    public async Task<UserTaskFormValidationResult> ValidateAndNormalizeAsync(ResolvedUserTaskForm form, string actionKey, JsonElement data,
        CancellationToken cancellationToken = default)
    {
        // Binding is the setup snapshot saved when the task was created, so rules cannot change for a pending task.
        var setup = ConfigurationJson.Read<WorkflowSetup>(form.Requested.Binding!);
        var key = form.Requested.Key;
        var stage = key.StartsWith(ReviewPrefix, StringComparison.Ordinal) ? setup.FindStage(key[ReviewPrefix.Length..]) : null;

        // Every completion, through /api/tasks or Elsa's native endpoint, passes here, so one check covers both.
        // System completions (timeouts) have no signed-in user and are not checked.
        var user = http.HttpContext?.User;
        var userId = user?.FindFirst("sub")?.Value ?? user?.FindFirst(ClaimTypes.NameIdentifier)?.Value; // same lookup as Elsa's identity resolver
        var action = stage?.Actions?.FirstOrDefault(x => string.Equals(x.Key, actionKey, StringComparison.OrdinalIgnoreCase));
        if (userId is not null && action?.DeniedMembers?.Contains(userId) == true)
            throw new ApiException(403, "You are not allowed to use this action.");

        var result = await new TaskDecisionValidator(stage).ValidateAsync(new DecisionData(actionKey, data), cancellationToken);
        return result.IsValid
            ? new(true, data.Clone())
            : new(false, Errors: result.Errors.Select(error => error.ErrorMessage).ToArray());
    }
}
