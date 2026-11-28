namespace IlWorkflow.Contracts.WorkflowConfigurations.Responses;

/// <summary>Public shape of one configuration version. Revision is an internal counter that grows on every save and publish.</summary>
public sealed record WorkflowConfigurationResponse(
    string WorkflowDefinitionId, int WorkflowVersion, long Revision, bool IsPublished, WorkflowSetup Configuration);

/// <summary>Result of validating a configuration version without publishing it. Failures return 400 instead.</summary>
public sealed record ValidateConfigurationResponse(bool Valid);
