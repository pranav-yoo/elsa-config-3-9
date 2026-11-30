using FluentValidation;
using System.Text.Json;
using Elsa.UserTasks.Contracts;
using Elsa.UserTasks.Models;

namespace IlWorkflow.Infrastructure.Workflows;

/// <summary>
/// Elsa calls this provider for EVERY task completion (through /api/tasks, or /elsa/api/user-tasks when ElsaApi:Enabled),
/// so the business rules in <see cref="TaskDecisionValidator"/> can never be skipped.
/// </summary>
public sealed class TicketFormProvider : IUserTaskFormProvider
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
        StageDefinition? stage = null;
        // The form key says what the task is; a missing stage never turns a review task into a correction.
        if (key.StartsWith(ReviewPrefix, StringComparison.Ordinal) && (stage = setup.FindStage(key[ReviewPrefix.Length..])) is null)
            return new(false, Errors: [$"Stage '{key[ReviewPrefix.Length..]}' is not in this task's workflow snapshot: the ticket was started on an older version of this application. Start a new ticket."]);

        var result = await new TaskDecisionValidator(stage, setup.Attributes).ValidateAsync(new DecisionData(actionKey, data), cancellationToken);
        // Elsa keeps only a "form-invalid" code, so the messages would never reach the caller: report them as a normal 400.
        if (!result.IsValid) throw new ValidationException(result.Errors);
        return new(true, data.Clone());
    }
}
