using System.Text.Json;
using FluentValidation;

namespace IlWorkflow.Core.AttributeConfigurations.Validators;

/// <summary>
/// Shape checks only: the definition id format and "configuration is a JSON object". The section/subsection structure
/// inside the object is not checked yet.
/// </summary>
public sealed class CreateAttributeVersionRequestValidator : AbstractValidator<CreateAttributeVersionRequest>
{
    public CreateAttributeVersionRequestValidator()
    {
        RuleFor(x => x.WorkflowDefinitionId).Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("workflow_definition_id is required.")
            .Matches(ValidationPatterns.DefinitionId, "workflow_definition_id");
        RuleFor(x => x.Configuration)
            .Must(configuration => configuration is { ValueKind: JsonValueKind.Object })
            .WithMessage("configuration is required and must be a JSON object.");
    }
}
