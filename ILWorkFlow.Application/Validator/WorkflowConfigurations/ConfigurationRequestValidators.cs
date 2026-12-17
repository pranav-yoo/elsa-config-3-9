using FluentValidation;
namespace ILWorkFlow.Application.Validator.WorkflowConfigurations;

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
        RuleFor(x => x.AttrConfigVersionId).NotNull().OverridePropertyName("attr_config_version_id")
            .WithMessage("attr_config_version_id is required: the workflow's attributes come from that attribute configuration version.");
    }
}

public sealed class GetConfigurationRequestValidator : AbstractValidator<GetConfigurationRequest>
{
    public GetConfigurationRequestValidator() =>
        RuleFor(x => x.WorkflowDefinitionId).NotEmpty().WithMessage("workflow_definition_id is required.");
}

public sealed class DefinitionIdValidator : AbstractValidator<string>
{
    public DefinitionIdValidator() => RuleFor(x => x).Matches(ValidationPatterns.DefinitionId, "workflow_definition_id");
}
