# Counting tasks per workflow by scope (issue #36)

Question: can Elsa.UserTasks 3.10.3 give `pending_count`, `assigned_count` and `completed_count` per workflow
definition, under the caller's list scope, and if not, how should the dashboard count API get them?

Sources (all Elsa 3.10.3, `lib/net10.0`):

- `~/.nuget/packages/elsa.usertasks/3.10.3/.../Elsa.UserTasks.xml` (package XML docs) and `Elsa.UserTasks.dll`,
  decompiled with `ilspycmd` (no public source for these types in the package).
- `elsa.usertasks.persistence.efcore` (`EFCoreUserTaskRepository`, `UserTaskEntityConfiguration`, `UserTaskRecord`,
  `UserTaskEventRecord`) and `elsa.usertasks.persistence.efcore.postgresql` (migrations), also decompiled.
- The local development database `ilworkflow` (schema `Elsa`), read only, to confirm table and value shapes.
- This repo: `TaskInfra.cs`, `TaskService.cs`, `Authorization/TaskAccessPolicy.cs`, `Workflows/TaskSnapshot.cs`,
  `Authentication.http` (role permissions), `GLOSSARY.md`.

## Short answer

No. `IUserTaskManager` has no count or group-by operation. The only way to get a number through it is
`QueryAsync(query, scopeKind, actor)` with `IncludeTotalCount = true`, which returns one `TotalCount` for one
filter (`WorkflowDefinitionId` is a filter, not a grouping). And two of the buckets cannot be expressed exactly
through it at all: "completed by me", and anything a **Supervisor** sees (Elsa denies them scope `All`, and list
scopes ignore our monitor grant). Recommendation: option (b), one `GROUP BY` against Elsa's tables, see the end.

## What Elsa offers

### The query model

`Elsa.UserTasks.Models.UserTaskQuery` (record) has: `TenantId`, `Scope`, `Cursor`, `Limit` (default 50),
`Search`, `Statuses`, `OnlyOverdue`, `OnlyWithoutDueDate`, `TaskType`, `PriorityFrom/To`, `DueFrom/To`,
`WorkflowDefinitionId`, `WorkflowInstanceId`, `Reference`, `Sort`, `Descending`, `IncludeTotalCount`.
No grouping field, no tag filter. Result: `UserTaskQueryResultDto(Items, NextCursor, int? TotalCount)`.

`IUserTaskManager.QueryAsync` (decompiled `DefaultUserTaskManager`):

1. `accessPolicy.CreateScopeAsync(actor, scopeKind)`; `null` means deny and the method returns `null`
   (XML doc: "Callers must treat null as a denial, never as 'no filter'").
2. Overwrites `TenantId` and `Scope` on the query, calls `IUserTaskRepository.QueryAsync`.
3. Maps every returned item through `UserTaskModelMapper.ToSummaryAsync` (one policy call per item).

`EFCoreUserTaskRepository.QueryAsync`: builds the filtered `IQueryable`, runs `CountAsync` when
`IncludeTotalCount`, then **always** fetches a page: `limit = Math.Clamp(Limit <= 0 ? 50 : Limit, 1, 200)`, takes
`limit + 1` rows, and `LoadAggregatesAsync` loads candidates, snapshot members, exclusions, events and operations
for those rows (one query each). So a "count only" call is at least: COUNT + page + 5 child loads, about 7 round
trips, even with `Limit = 1`.

### Statuses (`UserTaskStatus`)

`Unassigned, Available, Assigned, Completing, TimingOut, Cancelling, Completed, TimedOut, Cancelled` (0..8).
Stored as **strings** (`HasConversion<string>()`, max 32).

- `Unassigned`: open, no owner, **no candidates** (nobody can claim). `Available`: open, no owner, has candidates.
  (`DefaultUserTaskManager` create/release: `Assignee != null ? Assigned : HasCandidates ? Available : Unassigned`.)
- `Assigned`: open with an owner (claim or assign).
- `Completing` / `TimingOut` / `Cancelling`: a terminal command was accepted (the API answers 202) and the workflow is
  resuming; `DefaultUserTaskProjectionService` moves them to `Completed` / `TimedOut` / `Cancelled`.
- `CompletedBy` is set when completion is **requested** (`Completing`), and also on cancel (`Cancelling`).

### Scopes (`UserTaskQueryScopeKind`) and how the EF repository applies them

`DefaultUserTaskAccessPolicy.CreateScopeAsync`: deny guests and actors without `user-tasks:view`; deny `All` and
`NeedsAttention` unless `IsManager(actor)`, which requires the `user-tasks:supervise` permission (XML doc on
`IsManager`). Non-managers get `ExcludeBlocking = true`. Our `TaskAccessPolicy` delegates `CreateScopeAsync` to Elsa
unchanged ("Lists keep Elsa's own scope"); its monitor grant only applies to single-task reads and commands.

`EFCoreUserTaskRepository.BuildQuery` (all scopes: `TenantId = actor tenant`; non-managers also
`HealthSeverity <> Blocking`):

| Scope | Predicate |
|---|---|
| `Assigned` | assignee (`AssigneeProvider`, `AssigneeType`, `AssigneeId`) = me. **Any status, terminal included.** |
| `Available` | `AssigneeId IS NULL`, status not terminal, no `UserTaskExclusions` row for me, and I am a candidate: when `MembershipResolutionMode = Snapshot`, a `UserTaskSnapshotMembers` row for me; otherwise a `UserTaskCandidates` row for me as user, or for one of my groups by `ParticipantKey`. |
| `History` | status in (`Completed`, `TimedOut`, `Cancelled`) **and** any `UserTaskEvents` row with me as actor (claim, release, assign, complete...). Not "completed by me". |
| `All` | managers only: every task of the tenant (blocking included). |
| `NeedsAttention` | managers only: blocking, overdue, unowned open, or in a transitional status. |

### Tables and columns (PostgreSQL schema `Elsa`, confirmed in the dev DB)

- `"Elsa"."UserTasks"`: `"Id"`, `"TenantId"`, `"WorkflowDefinitionId"` (Elsa definition id, the same as
  `WorkflowConfigurations.DefinitionId`), `"WorkflowDefinitionVersion"`, `"Status"` (text), `"AssigneeProvider"`,
  `"AssigneeType"`, `"AssigneeId"`, `"HealthSeverity"` (text), `"MembershipResolutionMode"` (text), `"TagsJson"`
  (text holding a JSON array; our `UserTaskPostgreSqlModel` forces `text`), `"CompletionActorJson"` (JSON text of a
  `ParticipantReference`), `"CompletedAt"`, `"AssignedAt"`. Indexes include `(TenantId, Status)`,
  `(TenantId, WorkflowDefinitionId)`, `(TenantId, AssigneeProvider, AssigneeType, AssigneeId)`.
- `"Elsa"."UserTaskCandidates"`: `"TenantId"`, `"TaskId"`, `"ParticipantType"` (`User`/`Group`), `"Provider"`,
  `"ParticipantId"`, `"ParticipantKey"`.
- `"Elsa"."UserTaskSnapshotMembers"`, `"Elsa"."UserTaskExclusions"`: same participant columns.
- `"Elsa"."UserTaskEvents"`: `"TaskId"`, `"EventType"` (`Created`, `Claim`, `Release`, `Assign`,
  `CompletionRequested`, `Completed`, `Cancelled`, ...), `"ActorProvider"`, `"ActorType"`, `"ActorId"`.
  In the dev DB every `Completed` task has one `CompletionRequested` event by a `User` actor.

## Bucket definitions

"Me" = the actor's subject (provider, type `User`, id); "my groups" = `actor.Groups`. Every bucket is also filtered by
tenant and, for non-managers, `HealthSeverity <> 'Blocking'`, exactly as Elsa does.

| Bucket | Status | Owner | Who is counted |
|---|---|---|---|
| **pending** | `Unassigned`, `Available` | `AssigneeId IS NULL` | Agent: Elsa's `Available` predicate (candidate, not excluded); this never matches `Unassigned` because those have no candidates. Configurator (manager): all. Supervisor: tasks of workflows they monitor. |
| **assigned** | `Assigned` | not null | Agent: owner = me (Elsa's `Assigned` scope **plus** `Status = Assigned`, since that scope also returns finished tasks). Manager / Supervisor: any owner. |
| **completed** | `Completed` (proposal: also `Completing`, which is accepted and irreversible) | n/a | Agent: completed **by me** = a `CompletionRequested` event with me as actor (equivalently `CompletionActorJson` = me; prefer the event's relational columns). Manager / Supervisor: by anyone. `TimedOut` and `Cancelled` are not completed. |

Open decision for the issue: whether `Completing` counts as completed (my proposal) or is invisible for the few
seconds until the projection lands. Excluding it makes a task vanish from every bucket briefly.

Role mapping note: the issue says "approvers"; `GLOSSARY.md` has no such role. Reviewers are **Agents** (and
Configurators, who hold `*`). Requesters and Viewers hold `user-tasks:view` and get Elsa's own scopes.

## Findings that change the issue's assumptions

1. **Supervisors cannot use scope `All`.** The Supervisor role (`Authentication.http`) has `user-tasks:view, assign,
   cancel, update`, not `supervise`, so `CreateScopeAsync(..., All)` returns `null` and `QueryAsync` returns `null`.
   Granting `supervise` would be wrong too: `All` is tenant-wide, while the glossary says a Supervisor has
   "no access elsewhere" than the workflows they monitor. Their visibility comes from our `TaskAccessPolicy`
   monitor grant: task tag `monitor:<groupId>` (`TaskSnapshotTags.Monitor`) for one of their groups. No list scope
   applies it, and `UserTaskQuery` has no tag filter (`Search` does a fuzzy contains over title, summary, reference,
   type and tags; it cannot OR several groups and would match other text).
2. **"Completed by me" is not a scope.** `History` = finished tasks I ever touched, so a task I claimed, released, and
   Bob completed counts for me. `UserTaskQuery` cannot filter on the completer.
3. **`Assigned` scope includes finished tasks.** Always add `Statuses = [Assigned]` for the assigned bucket.

## Options

### (a) One total-count query per workflow per bucket through `IUserTaskManager`

`QueryAsync(new UserTaskQuery { WorkflowDefinitionId = id, Statuses = [...], Limit = 1, IncludeTotalCount = true }, scope, actor)`:
pending = (`Available`, [`Unassigned`,`Available`]) or (`All`, same) for managers; assigned = (`Assigned`, [`Assigned`])
or (`All`, [`Assigned`]); completed = (`History`, [`Completed`]) or (`All`, [`Completed`]).

- Correct: Elsa's own access rules, no schema coupling, survives Elsa upgrades.
- Wrong for Supervisors (denied, see finding 1), approximate for Agents' completed (finding 2).
- Cost: 3 buckets x W workflows x ~7 round trips (COUNT, a 2-row page, 5 child loads, plus a policy call per row).
  20 workflows is ~420 queries per dashboard load. Also needs the list of workflow ids first, and returns no row for
  workflows the caller cannot see only if we query each one. Parallelism is limited (one DbContext per call, fine,
  but it multiplies connections).

### (b) One GROUP BY against Elsa's tables reproducing the scope rules

One SQL per request (three `COUNT(*) FILTER (WHERE ...)` columns, `GROUP BY "WorkflowDefinitionId"`), with the
predicate chosen by role. Sketch for an Agent:

```sql
SELECT t."WorkflowDefinitionId",
  COUNT(*) FILTER (WHERE t."Status" IN ('Unassigned','Available') AND t."AssigneeId" IS NULL
                     AND NOT EXISTS (SELECT 1 FROM "Elsa"."UserTaskExclusions" x WHERE x."TenantId"=t."TenantId" AND x."TaskId"=t."Id"
                                     AND x."ParticipantType"='User' AND x."Provider"=@p AND x."ParticipantId"=@me)
                     AND CASE WHEN t."MembershipResolutionMode"='Snapshot'
                         THEN EXISTS (SELECT 1 FROM "Elsa"."UserTaskSnapshotMembers" m WHERE m."TenantId"=t."TenantId" AND m."TaskId"=t."Id"
                                      AND m."ParticipantType"='User' AND m."Provider"=@p AND m."ParticipantId"=@me)
                         ELSE EXISTS (SELECT 1 FROM "Elsa"."UserTaskCandidates" c WHERE c."TenantId"=t."TenantId" AND c."TaskId"=t."Id"
                                      AND ((c."ParticipantType"='User' AND c."Provider"=@p AND c."ParticipantId"=@me)
                                        OR (c."ParticipantType"='Group' AND c."ParticipantKey" = ANY(@groupKeys)))) END) AS pending_count,
  COUNT(*) FILTER (WHERE t."Status"='Assigned' AND t."AssigneeProvider"=@p AND t."AssigneeType"='User' AND t."AssigneeId"=@me) AS assigned_count,
  COUNT(*) FILTER (WHERE t."Status" IN ('Completed','Completing') AND EXISTS (SELECT 1 FROM "Elsa"."UserTaskEvents" e
                     WHERE e."TenantId"=t."TenantId" AND e."TaskId"=t."Id" AND e."EventType"='CompletionRequested'
                       AND e."ActorProvider"=@p AND e."ActorType"='User' AND e."ActorId"=@me)) AS completed_count
FROM "Elsa"."UserTasks" t
WHERE t."TenantId"=@tenant AND t."HealthSeverity" IS DISTINCT FROM 'Blocking'
GROUP BY t."WorkflowDefinitionId";
```

Configurator (manager): drop the per-user `EXISTS` and the blocking filter. Supervisor: replace them with
`t."TagsJson"::jsonb ?| @monitorTags` (`monitor:<groupId>` for each of their groups), pending/assigned/completed
by anyone. `@groupKeys` must be built exactly as Elsa's private `GetParticipantKey` does:
`$"{Provider}|{Type}|{Id}"`, e.g. `default|Group|56d644321e653c57` (confirmed in the dev DB). The query shape
(FILTER counts, `EXISTS` on events, `"TagsJson"::jsonb ?| array[...]`) was run against the dev DB.

- Correct for every role, including the two cases (a) cannot express; exact "completed by me".
- Cost: one statement, served by the existing `(TenantId, WorkflowDefinitionId)` / `(TenantId, Status)` indexes plus
  the child tables' `(TenantId, TaskId, ...)` indexes. Linear in the caller's visible tasks, not in workflows.
- Risk: couples us to Elsa's private persistence shape (table, column and enum-string names, the participant-key
  format, the scope rules in `BuildQuery`). Elsa may change them in any upgrade; our changelog does not own these
  tables. Mitigate with an integration test that seeds tasks and asserts the GROUP BY equals option (a)'s totals for
  Agent and Configurator, so an Elsa bump that drifts fails CI.

### (c) Other

- **(c1) LINQ on Elsa's `UserTasksElsaDbContext`** (public class; Elsa resolves it through
  `Store<UserTasksElsaDbContext, UserTaskRecord>`): same as (b) but typed, so enum-string conversions and column
  names come from Elsa's model and a renamed property breaks the build instead of the query. The supervisor tag
  test still needs raw SQL (our `TagsJson` is a converted text column EF cannot query into). Worth it if the team
  prefers no hand-written SQL; same coupling to `BuildQuery` semantics.
- **(c2) Our own counter table** fed by Elsa task notifications (`UserTaskCompleted`, etc.). Most code, eventual
  consistency, a new persisted shape; not justified for a dashboard.
- **(c3) Give Supervisors `user-tasks:supervise`** so (a) works for them: rejected, it widens their access tenant-wide
  against the glossary.

## Recommendation

Option (b): one `GROUP BY "WorkflowDefinitionId"` query in Infrastructure (next to `TaskInfra`), with the per-role
predicates above copied from Elsa 3.10.3's `EFCoreUserTaskRepository.BuildQuery` plus our monitor-tag grant for
Supervisors. Pick the predicate from the caller's permissions the same way Elsa does (`user-tasks:supervise` ->
manager; Supervisor -> monitor tags; otherwise own scope), never from a client-supplied scope. Guard it with an
integration test that compares against `IUserTaskManager.QueryAsync` totals for Agent and Configurator, and note the
Elsa version in a `shortcut:` comment so an upgrade rechecks it. Use (c1) instead of raw SQL if typed queries are
preferred. Option (a) is only acceptable if Supervisors are dropped from the dashboard and "completed" may mean
"finished tasks I touched".
