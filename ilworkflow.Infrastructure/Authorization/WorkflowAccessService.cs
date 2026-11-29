using Elsa.UserTasks.Contracts;
using Elsa.UserTasks.Models;
using Elsa.Workflows.Management.Filters;
using Elsa.Workflows.Management;
using IlWorkflow.Infrastructure.Persistence;
using IlWorkflow.Infrastructure.Workflows;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace IlWorkflow.Infrastructure.Authorization;

/// <summary>
/// Decides whether a user may read one workflow instance (a ticket). Elsa's own instance permission is all-or-nothing;
/// this allows: supervisors, the requester, the workflow's listed supervisors, and anyone who has (or had) one of its tasks.
/// </summary>
public sealed class WorkflowAccessService(IWorkflowInstanceStore instances, IUserTaskRepository tasks,
    IUserTaskIdentityResolver identities, IUserTaskAccessPolicy access, ApplicationDbContext db)
{
    public async Task<bool> CanReadInstanceAsync(string id, ClaimsPrincipal user, CancellationToken ct)
    {
        // 1. The instance must exist and belong to the caller's organization.
        var instance = await instances.FindAsync(new WorkflowInstanceFilter { Id = id }, ct);
        if (instance is null) return false;
        var tenant = user.FindFirstValue("tenant") ?? "";
        if ((instance.TenantId ?? "") != tenant) return false;

        // 2. Global supervisors and the requester may always read it.
        if (PermissionChecks.IsSupervisor(user)) return true;
        var subject = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
        if (instance.WorkflowState.Output.TryGetValue(TicketState.Requester, out var requester) && requester?.ToString() == subject) return true;

        // 3. Supervisors listed in the configuration version this instance runs.
        if (subject is not null && await IsListedSupervisorAsync(instance.DefinitionVersionId, subject, ct)) return true;

        // 4. Anyone who has, could claim, or once handled one of its tasks. Ask Elsa's repository with the actor's own
        //    scope (never load all tasks and filter afterwards). History lets previous participants follow the ticket.
        var actor = await identities.ResolveAsync(user, ct);
        if (actor is null) return false;
        foreach (var kind in new[] { UserTaskQueryScopeKind.Assigned, UserTaskQueryScopeKind.Available, UserTaskQueryScopeKind.History })
        {
            var scope = await access.CreateScopeAsync(actor, kind, ct);
            if (scope is null) continue;
            var result = await tasks.QueryAsync(new UserTaskQuery { TenantId = tenant, Scope = scope, WorkflowInstanceId = id, Limit = 1 }, ct);
            if (result.Items.Count > 0) return true;
        }
        return false;
    }

    private async Task<bool> IsListedSupervisorAsync(string definitionVersionId, string subject, CancellationToken ct)
    {
        var configuration = await db.WorkflowConfigurations.Where(x => x.DefinitionVersionId == definitionVersionId)
            .Select(x => x.ConfigurationJson).SingleOrDefaultAsync(ct);
        return configuration is not null && ConfigurationJson.Read<WorkflowSetup>(configuration).Supervisors?.Contains(subject) == true;
    }
}
