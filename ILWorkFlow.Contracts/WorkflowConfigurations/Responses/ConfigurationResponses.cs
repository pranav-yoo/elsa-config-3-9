namespace ILWorkFlow.Contracts.WorkflowConfigurations.Responses;

/// <summary>Public shape of one configuration version. Revision is an internal counter that grows on every save and publish.</summary>
public sealed record WorkflowConfigurationResponse(
    string WorkflowDefinitionId, int WorkflowVersion, int? AttrConfigVersionId, long Revision, bool IsPublished, WorkflowSetup Configuration);

/// <summary>One entry of the version list (POST .../get-version): the version and its state, without its configuration.</summary>
/// <param name="Status">Draft (editable, including an unpublished version), Published (the newest published version: new tickets start on it) or Retired
/// (published before, since replaced; tickets already running on it keep it).</param>
public sealed record WorkflowVersionResponse(int WorkflowVersion, string Status, long Revision, int? AttrConfigVersionId);

/// <summary>Result of validating a configuration version without publishing it. Failures return 400 instead.</summary>
public sealed record ValidateConfigurationResponse(bool Valid);
