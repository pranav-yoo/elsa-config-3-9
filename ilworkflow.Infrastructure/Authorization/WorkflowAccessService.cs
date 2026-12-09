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
/// this allows: configurators, the requester, members of the workflow's monitor groups, and anyone who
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
        var caller = Caller.From(user);
        var tenant = caller.Tenant;
        if ((instance.TenantId ?? "") != tenant) return false;

        // 2. Configurators, the requester and monitors (of the configuration version this instance runs).
        // Only monitors need the setup; skip the query for callers in no group.
        var configuration = caller.Groups.Count == 0 ? null : await db.WorkflowConfigurations.AsNoTracking()
            .Where(x => x.TenantId == tenant && x.DefinitionVersionId == instance.DefinitionVersionId)
            .Select(x => x.ConfigurationJson).SingleOrDefaultAsync(ct);
        var setup = configuration is null ? NoSetup : ConfigurationJson.Read<WorkflowSetup>(configuration);
        if (WorkflowAccess.CanRead(caller, TicketState.GetRequester(instance.WorkflowState.Output), setup)) return true;

        // 3. Anyone who has, could claim, or once handled one of its tasks. Ask Elsa's repository with the actor's own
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

    /// <summary>Stands in for a missing configuration: nobody monitors it.</summary>
    private static readonly WorkflowSetup NoSetup = new("", []);
}
