using System.Text.Json;
using FluentValidation;
namespace ILWorkFlow.Infrastructure.Workflows.Rules;

/// <summary>The button a user pressed (<paramref name="Action"/>) and the JSON they sent with it.</summary>
public sealed record DecisionData(string Action, JsonElement Data);

/// <summary>
/// Validates the data sent when a task is completed. Elsa calls this through <c>TicketFormProvider</c>
/// for every completion, so no endpoint can skip it. Elsa itself already rejects action keys
/// that the task does not offer (HTTP 422 "invalid-action").
/// </summary>
public sealed class TaskDecisionValidator : AbstractValidator<DecisionData>
{
    /// <param name="stage">The stage of a review task, or null for a correction task.</param>
    /// <param name="attributes">The workflow's declared attributes; a RESUBMIT must match them.</param>
    public TaskDecisionValidator(StageDefinition? stage, AttributeDefinition[]? attributes = null)
    {
        RuleFor(x => x.Data.ValueKind).Equal(JsonValueKind.Object).WithMessage("Supply a data object.");
        When(x => x.Data.ValueKind == JsonValueKind.Object, () =>
        {
            if (stage is null) RuleFor(x => x).Custom(CheckResubmit);
            else RuleFor(x => x).Custom((decision, context) => CheckReview(stage, decision, context));
            // New attributes (a RESUBMIT, or an action from the workflow-instances API) replace the old ones, so they are
            // checked as a whole ticket (required ones included).
            RuleFor(x => x.Data.GetProperty("attributes")).SetValidator(new TicketAttributesValidator(attributes))
                .When(x => x.Data.TryGetProperty("attributes", out var a) && a.ValueKind == JsonValueKind.Object);
        });
    }

    /// <summary>A correction task offers only RESUBMIT, with the (possibly changed) ticket attributes.</summary>
    private static void CheckResubmit(DecisionData decision, ValidationContext<DecisionData> context)
    {
        if (!decision.Data.TryGetProperty("attributes", out var attributes) || attributes.ValueKind != JsonValueKind.Object)
            context.AddFailure("RESUBMIT requires an \"attributes\" object.");
        if (decision.Data.EnumerateObject().Any(field => field.Name != "attributes"))
            context.AddFailure("RESUBMIT accepts only \"attributes\".");
    }

    /// <summary>A review task accepts an optional comment, a reason (required when the action says so) and the ticket's
    /// current attributes (sent by the workflow-instances API, which owns the data).</summary>
    private static void CheckReview(StageDefinition stage, DecisionData decision, ValidationContext<DecisionData> context)
    {
        foreach (var field in decision.Data.EnumerateObject())
            if (field.Name == "attributes" ? field.Value.ValueKind != JsonValueKind.Object
                : field.Name is not ("reason" or "comment") || field.Value.ValueKind != JsonValueKind.String)
                context.AddFailure("Only string \"reason\" and \"comment\" fields and an \"attributes\" object are accepted.");

        var action = stage.Actions?.FirstOrDefault(x => string.Equals(x.ActionKey, decision.Action, StringComparison.OrdinalIgnoreCase));
        if (action is null)
        {
            context.AddFailure($"Unknown action '{decision.Action}'.");
            return;
        }

        var hasReason = decision.Data.TryGetProperty("reason", out var reason)
            && reason.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(reason.GetString());
        if (action.RequireReason && !hasReason)
            context.AddFailure($"{action.DisplayLabel} requires a reason.");
    }
}
