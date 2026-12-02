using Elsa.UserTasks.Contracts;
using Elsa.UserTasks.Models;
using Elsa.Workflows.Management.Filters;
using Elsa.Workflows.Management;
using IlWorkflow.Infrastructure.Groups;
using IlWorkflow.Infrastructure.Persistence;
using IlWorkflow.Infrastructure.Workflows;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace IlWorkflow.Infrastructure.Authorization;

/// <summary>
/// Decides whether a user may read one workflow instance (a ticket). Elsa's own instance permission is all-or-nothing;
/// this allows: overall supervisors, the requester, members of the workflow's supervisor or observer groups, and anyone who
/// has (or had) one of its tasks.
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
        if (subject is not null && TicketState.GetRequester(instance.WorkflowState.Output) == subject) return true;

        // 3. Members of the workflow's supervisor or observer groups (of the configuration version this instance runs).
        if (await IsWorkflowSupervisorOrObserverAsync(instance.DefinitionVersionId, GroupClaims.Of(user), ct)) return true;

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

    private async Task<bool> IsWorkflowSupervisorOrObserverAsync(string definitionVersionId, HashSet<string> userGroups, CancellationToken ct)
    {
        if (userGroups.Count == 0) return false;
        var configuration = await db.WorkflowConfigurations.Where(x => x.DefinitionVersionId == definitionVersionId)
            .Select(x => x.ConfigurationJson).SingleOrDefaultAsync(ct);
        if (configuration is null) return false;
        var setup = ConfigurationJson.Read<WorkflowSetup>(configuration);
        return (setup.SupervisorGroups ?? []).Concat(setup.ObserverGroups ?? []).Any(userGroups.Contains);
    }
}
