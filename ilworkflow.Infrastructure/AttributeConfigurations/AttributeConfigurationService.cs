using Elsa.Workflows;
using FluentValidation;
using IlWorkflow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace IlWorkflow.Infrastructure.AttributeConfigurations;

/// <summary>Inserts attribute versions. A version is never updated: a change is a new version.</summary>
public sealed class AttributeConfigurationService(ApplicationDbContext db, IIdentityGenerator ids) : IAttributeConfigurationService
{
    // Same tenant convention as WorkflowConfigurationService, so a configuration and its attribute version always match.
    private const string Tenant = "";

    public async Task<AttributeConfiguration> CreateVersionAsync(CreateAttributeVersionRequest request, CancellationToken ct)
    {
        await new CreateAttributeVersionRequestValidator().ValidateAndThrowAsync(request, ct);
        var definitionId = request.WorkflowDefinitionId!;

        var latest = await db.AttributeConfigurations
            .Where(x => x.TenantId == Tenant && x.WorkflowDefinitionId == definitionId)
            .MaxAsync(x => (int?)x.AttributeVersion, ct);
        var row = db.AttributeConfigurations.Add(new AttributeConfiguration
        {
            AttributeVersionId = ids.GenerateId(),
            TenantId = Tenant,
            WorkflowDefinitionId = definitionId,
            AttributeVersion = (latest ?? 0) + 1,
            CreatedAt = DateTimeOffset.UtcNow,
            ConfigurationJson = request.Configuration!.Value.GetRawText(),
        }).Entity;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Two inserts for the same definition read the same latest version; the unique index let only one win.
            throw new ApiException(409, $"Another attribute version of '{definitionId}' was saved at the same time. Send the request again.");
        }
        return row;
    }
}
