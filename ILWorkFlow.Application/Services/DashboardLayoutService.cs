using System.Security.Claims;
using FluentValidation;
using ILWorkFlow.Application.Validator.DashboardLayouts;
using ILWorkFlow.Contracts.DashboardLayouts;

namespace ILWorkFlow.Application.Services;

/// <summary>Read and save dashboard layouts (POST /api/v1/dashboard-layouts/get and /save).</summary>
public sealed class DashboardLayoutService(IDashboardLayoutInfra layouts)
{
    /// <summary>The saved order, or the dashboard attributes in configuration order when none is saved.</summary>
    public async Task<IReadOnlyList<DashboardColumn>> GetAsync(GetDashboardLayoutRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.WorkflowDefinitionId) || request.AttributeVersionId is not > 0)
            throw Errors.Validation("workflow_definition_id and attribute_version_id (> 0) are required.");
        var (_, payload) = await ConfigurationAsync(request.WorkflowDefinitionId, request.AttributeVersionId.Value, ct);
        return DashboardLayout.Columns(payload, await layouts.FindKeysAsync(request.WorkflowDefinitionId, request.AttributeVersionId.Value, ct));
    }

    /// <summary>Saves a new order. Only once the attribute configuration is ACTIVE (then it can no longer change).</summary>
    public async Task<IReadOnlyList<DashboardColumn>> SaveAsync(ClaimsPrincipal caller, SaveDashboardLayoutRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.WorkflowDefinitionId) || request.AttributeVersionId is not > 0)
            throw Errors.Validation("workflow_definition_id and attribute_version_id (> 0) are required.");
        var (definitionId, version) = (request.WorkflowDefinitionId, request.AttributeVersionId.Value);
        var (status, payload) = await ConfigurationAsync(definitionId, version, ct);
        if (status != "ACTIVE") // case-sensitive, as the office stores it
            throw new DomainException(ErrorCode.Conflict,
                $"Attribute configuration version {version} of '{definitionId}' is {status}; a dashboard layout can be saved only once it is ACTIVE.");
        await new SaveDashboardLayoutRequestValidator(DashboardLayout.Attributes(payload)).ValidateAndThrowAsync(request, ct);

        var keys = request.DashboardConfig!.OrderBy(c => c.Sequence).Select(c => c.AttributeKey!).ToList();
        await layouts.SaveAsync(definitionId, version, keys, Caller.From(caller).Id ?? "", ct);
        return DashboardLayout.Columns(payload, keys);
    }

    private async Task<(string Status, ILWorkFlow.Contracts.WorkFlow.Attributes.AttributeConfigurationPayload Payload)> ConfigurationAsync(
        string definitionId, int version, CancellationToken ct) =>
        await layouts.FindConfigurationAsync(definitionId, version, ct)
        ?? throw new DomainException(ErrorCode.NotFound, $"Attribute configuration version {version} of '{definitionId}' does not exist.");
}
