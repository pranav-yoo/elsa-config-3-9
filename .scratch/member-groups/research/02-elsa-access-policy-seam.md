# 02 — Elsa task access policy seam (Elsa.UserTasks 3.10.3)

Answers `.scratch/member-groups/issues/02-elsa-access-policy-seam.md`.

**Sources.** Observed = decompiled with `ilspycmd` 11.2 from
`ilworkflow.API/bin/Debug/net10.0/Elsa.UserTasks.dll` and `Elsa.UserTasks.Persistence.EFCore.dll` (3.10.3), plus
`~/.nuget/packages/elsa.usertasks/3.10.3/lib/net10.0/Elsa.UserTasks.xml`. GitHub source was not consulted; the
decompiled 3.10.3 binary is what actually runs here. Anything marked *(inferred)* was not observed directly.

## Short answer

Yes for per-task decisions: `IUserTaskAccessPolicy` is the single gate every `IUserTaskManager` read and command goes
through, and it is a plain DI singleton you can wrap. **No** for the list: `CreateScopeAsync` never sees the query, and
the only scope that is not "my own tasks" is the tenant-wide manager scope, so a "tasks of my supervised workflows" list
needs our code to set `UserTaskQuery.WorkflowDefinitionId` (one workflow per query) and must not be offered through the
generic `IUserTaskManager.QueryAsync` path without pinning it. No custom SQL is needed either way.

## 1. IUserTaskAccessPolicy and DefaultUserTaskAccessPolicy

`Elsa.UserTasks.Contracts.IUserTaskAccessPolicy`:

- `Task<UserTaskQueryScope?> CreateScopeAsync(UserTaskActor actor, UserTaskQueryScopeKind kind, CancellationToken)` —
  XML doc: "Builds the authorization predicate for a list request, or returns `null` when the actor may not list in the
  requested scope at all. Callers must treat `null` as a denial, never as 'no filter'."
- `Task<bool> AuthorizeAsync(UserTask task, UserTaskActor actor, UserTaskAccessOperation operation, CancellationToken)`
  — plain `bool`; no reason code. Callers turn `false` into `null`/404 (reads) or `"forbidden"` (commands).

`UserTaskAccessOperation` (enum, in order): `ReadSummary, ReadProtected, Claim, Release, Assign, UpdateScheduling,
Complete, Cancel, Manage, IssueInvitation, RetryResolution`.

`Elsa.UserTasks.Services.DefaultUserTaskAccessPolicy.AuthorizeAsync`, in order:

1. `task.TenantId != actor.Subject.TenantId` → false.
2. `!actor.HasPermission(RequiredPermission(operation))` → false. `RequiredPermission` (private static) =
   `new Permission("user-tasks", verb)` with verb: ReadSummary/ReadProtected → `view`; Claim/Release → `claim`;
   Complete → `complete`; Assign → `assign`; UpdateScheduling → `update`; Cancel → `cancel`;
   Manage/RetryResolution → `supervise`; IssueInvitation → `invite`; default `view`.
3. Guest actor (`GuestTaskId != null`) → only ReadSummary/ReadProtected/Complete on its own assigned task.
4. `IsManager(actor)` (private static) = `!actor.IsGuest && actor.IsManager && actor.HasPermission("user-tasks","supervise")`.
   XML doc: "The actor flag on its own is host-supplied metadata and is never sufficient."
5. `task.HealthSeverity == Blocking && !manager` → false.
6. Per operation (assignee = `task.Assignee` matches subject; candidate = `IsCandidate` (user/group candidates, or
   snapshot members, minus `ExcludedUsers`); completer = `task.CompletedBy`; participant = any `task.Events[].Actor`):

| Operation | Default rule |
|---|---|
| ReadSummary | manager \| assignee \| candidate \| completer \| participant |
| ReadProtected | manager \|\| (terminal ? completer : assignee) |
| Claim | not terminal && status ≤ Available(1) && candidate && not excluded |
| Release | not terminal && assignee (manager is **not** enough) |
| Assign | manager |
| UpdateScheduling | manager |
| Complete | terminal ? completer : assignee |
| Cancel / Manage / IssueInvitation / RetryResolution | manager |
| other | false |

Note: step 2 runs first, so a supervisor-group grant for Assign also needs the decorator to decide **instead of**
`user-tasks:assign` (the inner policy will say false without it). Elsa's own FastEndpoints
(`Elsa.UserTasks.Endpoints.AssignEndpoint` etc.) additionally call `RequirePermission("user-tasks","assign")` before
the manager; our `TasksController` does not, so only the policy matters on our API.

`DefaultUserTaskAccessPolicy.CreateScopeAsync`: `null` if guest or no `user-tasks:view`; `null` if not manager and kind
is `All` or `NeedsAttention`; else `new UserTaskQueryScope(tenant, actor.Subject, actor.Groups, IsManager: manager,
Kind: kind, ExcludeBlocking: !manager)`.

Where `actor.IsManager` comes from: `DefaultClaimsIdentityResolver` sets it to `IsInRole("user-tasks:manager") ||
HasPermission("user-tasks","supervise")`.

## 2. Does IUserTaskManager call AuthorizeAsync everywhere?

`DefaultUserTaskManager` (ctor takes `IUserTaskAccessPolicy accessPolicy`, registered scoped):

| Member | Check |
|---|---|
| `QueryAsync(query, scopeKind, actor)` | `CreateScopeAsync` only; overwrites `query.TenantId` and `query.Scope`; **no per-item ReadSummary**. Each item goes through `UserTaskModelMapper.ToSummaryAsync`, which calls `AuthorizeAsync` for the 8 action ops (Claim, Release, Assign, UpdateScheduling, Complete, Cancel, IssueInvitation, RetryResolution) to fill `AllowedActions`. |
| `GetAsync` | ReadSummary, then `ToDetailAsync` (also ReadProtected for protected fields) |
| `GetCapabilitiesAsync` | ReadSummary; `UserTaskCapabilities.CanManage` uses `actor.IsManager` directly, not the policy |
| `GetEventsAsync` | ReadSummary (else null); events empty unless ReadProtected |
| `RevealFieldAsync` | ReadProtected |
| `ClaimAsync` / `ReleaseAsync` / `AssignAsync` / `UpdateSchedulingAsync` | via private `MutateAsync`: Claim / Release / Assign / UpdateScheduling, else `"forbidden"` |
| `CompleteAsync` | Complete |
| `CancelAsync` | Cancel |
| `RetryResolutionAsync` | RetryResolution |
| `TimeoutAsync` | none (system op, no actor) |
| `ProjectAsync` | none (materialisation) |

`DefaultUserTaskInvitationService` also calls `AuthorizeAsync(..., IssueInvitation)`. So yes: every actor-facing
command and single-task read goes through `AuthorizeAsync`; lists go through `CreateScopeAsync`.

Policy-independent bits *(observed)*: `AssignAsync`'s mutation rejects cross-tenant assignee, excluded assignee (unless
`AllowManagerExclusionOverride` + reason) and terminal tasks; it does not require the assignee to be a candidate.
`ToSummaryAsync`/`ToDetailAsync` gate some fields (e.g. `CompletedBy`) on `actor.IsManager`, not on the policy — a
workflow supervisor who is not a global manager will see the manager-less view of those fields.

## 3. Registering a decorator

`Elsa.UserTasks.Extensions.ServiceCollectionExtensions.AddUserTasksServices` (called from
`UserTasksFeature.Apply`, i.e. inside `AddElsa`):

```csharp
services.TryAddSingleton<IUserTaskAccessPolicy, DefaultUserTaskAccessPolicy>();
services.TryAddScoped<IUserTaskManager, DefaultUserTaskManager>();
```

- `DefaultUserTaskAccessPolicy` is `public sealed`, parameterless, stateless. Sealed → cannot subclass; wrap it.
  Its helpers (`IsManager`, `IsCandidate`, `RequiredPermission`) are `private static` → not reusable.
- Registered **singleton**. A decorator that needs `ApplicationDbContext` (scoped) must either be registered scoped
  (fine: its consumers `DefaultUserTaskManager`, `DefaultUserTaskInvitationService`, endpoints and our
  `WorkflowAccessService` are all scoped/transient *(inferred for endpoints)*) or use `IServiceScopeFactory`/a cache.
  Check no other singleton consumes `IUserTaskAccessPolicy` before going scoped: in this decompile only the scoped
  services above and endpoints take it (grep of `IUserTaskAccessPolicy` ctor params) *(observed for Elsa.UserTasks.dll
  only)*.
- The repo already uses this exact pattern for `IUserTaskWorkflowResumer`
  (`ilworkflow.Infrastructure/DependencyInjection.cs` lines ~87-90: register the concrete default, then
  `services.AddScoped<IUserTaskWorkflowResumer>(sp => ActivatorUtilities.CreateInstance<SiblingTaskFinalizer>(sp))`
  after `AddElsa`; a later `Add*` wins over the earlier `TryAdd*` for single resolution).

Sketch *(not compiled)*:

```csharp
services.AddSingleton<DefaultUserTaskAccessPolicy>();
services.AddScoped<IUserTaskAccessPolicy, WorkflowGroupAccessPolicy>();

sealed class WorkflowGroupAccessPolicy(DefaultUserTaskAccessPolicy inner, IWorkflowGroups groups) : IUserTaskAccessPolicy
{
    public Task<UserTaskQueryScope?> CreateScopeAsync(UserTaskActor a, UserTaskQueryScopeKind k, CancellationToken ct) =>
        inner.CreateScopeAsync(a, k, ct);

    public async Task<bool> AuthorizeAsync(UserTask t, UserTaskActor a, UserTaskAccessOperation op, CancellationToken ct)
    {
        if (await inner.AuthorizeAsync(t, a, op, ct)) return true;
        if (a.IsGuest || t.TenantId != a.Subject.TenantId) return false;           // keep Elsa's tenant + guest rules
        return op switch
        {
            Assign or Release => !t.IsTerminal && await groups.IsSupervisorAsync(a, t.WorkflowDefinitionId, ct),
            ReadSummary or ReadProtected => await groups.IsObserverOrSupervisorAsync(a, t.WorkflowDefinitionId, ct),
            _ => false,
        };
    }
}
```

Points to settle in the design, not in Elsa:
- Grant is additive (OR with inner). Elsa's `Blocking`-health rule and the `user-tasks:<verb>` permission check are
  bypassed for the extra grants unless the decorator repeats them.
- `AuthorizeAsync` is called 8+ times per task per list row (`ToSummaryAsync`), so group lookup must be cached per
  request (scoped) — otherwise N×8 DB hits per page.
- `UserTask.WorkflowDefinitionId` is the logical definition id (not the version id) *(inferred: set from
  `UserTaskMaterialization.WorkflowDefinitionId` in `ProjectAsync`; `WorkflowDefinitionVersion` is a separate int)*.
  Our existing per-workflow supervisor list (`WorkflowAccessService.IsListedSupervisorAsync`) is keyed by
  `DefinitionVersionId`, so the lookup key differs.

## 4. "Tasks of my supervised workflows" list via CreateScopeAsync + WorkflowDefinitionId

`UserTaskQueryScope` (public sealed record, positional, constructible by us):
`(TenantId, Subject, Groups, IsManager = false, Kind = Assigned, ExcludeBlocking = true)`;
`RequiresManager => Kind is All or NeedsAttention`.

`EFCoreUserTaskRepository` query filter (the store used here, `UseUserTasks(... UseEntityFrameworkCore(ef =>
ef.UsePostgreSql))`):
- `query.WorkflowDefinitionId` → `WHERE WorkflowDefinitionId = @id` (indexed `(TenantId, WorkflowDefinitionId)`).
- Scope tenant mismatch → empty. `Scope == null` → **no filter**.
- `ExcludeBlocking` → hides `HealthSeverity == Blocking`.
- `RequiresManager`: if `!scope.IsManager` → empty; else `All` → whole tenant, `NeedsAttention` → blocking / overdue /
  unassigned-open / statuses 3-5.
- Else `Assigned` (assignee = subject), `Available` (open, unassigned, candidate by user/group/snapshot, not excluded),
  `History` (terminal and subject has an event).

So:
- `UserTaskQuery { WorkflowDefinitionId = X, Scope = new UserTaskQueryScope(tenant, subject, groups, IsManager: true,
  Kind: All) }` passed to **`IUserTaskRepository.QueryAsync`** gives all tasks of workflow X with no custom SQL — the
  same "build a scope, ask the repository" pattern `WorkflowAccessService.CanReadInstanceAsync` already uses (it calls
  `access.CreateScopeAsync` then `tasks.QueryAsync(new UserTaskQuery { TenantId, Scope, WorkflowInstanceId, Limit = 1 })`).
  `NeedsAttention` works the same way for a supervisor inbox.
- Limits: `WorkflowDefinitionId` is a single string, so several supervised workflows = one query per workflow and
  merged paging is ours *(observed: no list-valued filter on `UserTaskQuery`)*. Summaries can be built with the public
  `UserTaskModelMapper.ToSummaryAsync(task, actor, policy)`.
- **Do not** make the decorator's `CreateScopeAsync` return an `IsManager: true` scope for workflow supervisors:
  `CreateScopeAsync` does not receive the query, and `DefaultUserTaskManager.QueryAsync` keeps the caller's
  `WorkflowDefinitionId` (it only replaces TenantId/Scope), so any `GET /tasks?scope=all` without a workflow filter
  would list the whole tenant. Today `TasksController.List` does not even expose a `workflow_definition_id` parameter.
- Per-item `ReadSummary` is **not** applied by `QueryAsync`, so the scope (or our own query) is the only list filter.

## Bottom line for the ticket

- Per-task grants (Assign/Release for supervisor group, ReadSummary/ReadProtected for observer group): one scoped
  decorator class + two DI lines; works for every `TasksController` endpoint and `WorkflowAccessService`.
- Supervised-workflow list: a small controller/service method that builds an `All`/`NeedsAttention` scope itself and
  calls `IUserTaskRepository.QueryAsync` with `WorkflowDefinitionId`, after checking the caller is in that workflow's
  supervisor/observer group. No repository change, no SQL.
