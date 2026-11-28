using FluentValidation;

namespace IlWorkflow.Core.WorkflowConfigurations.Validators;

public sealed class SaveConfigurationRequestValidator : AbstractValidator<SaveConfigurationRequest>
{
    public SaveConfigurationRequestValidator()
    {
        RuleFor(x => x.Configuration).NotNull().WithMessage("Configuration is required.");
        // A blank workflow_definition_id means "none": the service creates a new definition with a generated ID.
        RuleFor(x => x.WorkflowDefinitionId!).SetValidator(new DefinitionIdValidator()).When(x => !string.IsNullOrWhiteSpace(x.WorkflowDefinitionId));
        RuleFor(x => x.WorkflowDefinitionId).Must(id => !string.IsNullOrWhiteSpace(id))
            .When(x => x.WorkflowVersion is not null)
            .WithMessage("workflow_definition_id is required when workflow_version is supplied.");
    }
}

public sealed class GetConfigurationRequestValidator : AbstractValidator<GetConfigurationRequest>
{
    public GetConfigurationRequestValidator() =>
        RuleFor(x => x.WorkflowDefinitionId).NotEmpty().WithMessage("workflow_definition_id is required.");
}

public sealed class DefinitionIdValidator : AbstractValidator<string>
{
    public DefinitionIdValidator() => RuleFor(x => x).NotEmpty().Matches("^[A-Za-z0-9][A-Za-z0-9_-]{0,127}$")
            .WithMessage("workflow_definition_id must start with a letter or digit and use only letters, digits, '_' or '-' (max 128 characters).");
}
