using System.Text.Json;
using FluentValidation;
namespace ILWorkFlow.Application.Validator.Tickets;

/// <summary>Body of POST /api/v1/tickets. The attributes are stored as sent; this API does not interpret them.</summary>
public sealed class StartTicketRequestValidator : AbstractValidator<StartTicketRequest>
{
    public StartTicketRequestValidator()
    {
        RuleFor(x => x.WorkflowDefinitionId).Matches(ValidationPatterns.DefinitionId, "workflow_definition_id");
        RuleFor(x => x.Attributes).Must(a => a is null || a.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Null)
            .WithMessage("attributes must be an object.");
        RuleFor(x => x.CorrelationId).MaximumLength(200);
    }
}
