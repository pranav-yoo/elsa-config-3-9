# Filtering and paging Elsa tasks by instance data

Research for issue #35. Question: can the task list (today `GET /api/v1/instance-management/tasks`, to become `POST`)
filter by `workflow_definition_id`, `instance_number`, `stage_key`, created from/to and attribute filters
(`{attribute_key, operator, value}`, as `POST /workflow-instances/search`) while keeping Elsa's cursor paging,
`include_total_count` and the access-policy scope (assigned / available / history / all)?

Sources: Elsa 3.10.3 packages in `~/.nuget/packages` (`Elsa.UserTasks.xml`, and the DLLs decompiled with
`ilspycmd` 11.2, because the XML docs only cover `OnlyOverdue`/`OnlyWithoutDueDate`), the dev database
(`ilworkflow` on port 5432), and this repo. "Repo" below means `EFCoreUserTaskRepository` in
`Elsa.UserTasks.Persistence.EFCore` 3.10.3.

## 1. What `UserTaskQuery` filters on natively

`Elsa.UserTasks.Models.UserTaskQuery` (Elsa.UserTasks.dll) has these filter members; the repo's private static
`BuildQuery(UserTasksElsaDbContext, UserTaskQuery)` turns each into one `Where`:

| Member | Shape | Predicate in `BuildQuery` |
|---|---|---|
| `Statuses` | **list** | `statuses.Contains(x.Status)` |
| `TaskType` | single string | `x.TaskType == query.TaskType` |
| `WorkflowDefinitionId` | single string | `x.WorkflowDefinitionId == ...` |
| `WorkflowInstanceId` | single string | `x.WorkflowInstanceId == ...` |
| `Reference` | single string | `x.Reference == ...` (exact; InMemory repo is case-insensitive) |
| `PriorityFrom` / `PriorityTo` | int range | `Priority >= / <=` |
| `DueFrom` / `DueTo` | date range | `DueAt >= / <=` |
| `OnlyOverdue`, `OnlyWithoutDueDate` | bool | `IsOverdue`, `DueAt == null` |
| `Search` | free text | `Contains` over Title, Summary, Reference, TaskType and each tag |
| `Scope` | set by `DefaultUserTaskManager.QueryAsync` from `IUserTaskAccessPolicy.CreateScopeAsync` | authorization predicate (below) |

Paging members: `Cursor`, `Limit` (repo clamps to 1..200), `Sort` (`created` default, `due`, `priority`, `title`,
`updated`), `Descending`, `IncludeTotalCount`.

Not available natively:

- **No list filter** except `Statuses`. Instance id, definition id, reference and task type take one value each.
- **No correlation-id filter.** `UserTaskRecord` has no `CorrelationId` column. The correlation id is stored twice:
  in `WorkflowInstanceReference` (set by `UserTask` activity from `WorkflowExecutionContext.CorrelationId`,
  `UserTask.cs` line 135) and, for our tasks, in `Reference` (`TicketReview.cs` line 61 sets
  `Reference = CorrelationId`). Only `Reference` is filterable, single value, and it has **no index**.
- **No created-at range.** `CreatedAt` is only a sort/cursor key (there is an index `IX_UserTasks_Tenant_CreatedAt`).
- **Nothing about our data** (attributes, instance status, current stage) - Elsa has no join to our tables.

`IUserTaskRepository.QueryAsync(UserTaskQuery)` is the only query entry point; the EF repo's other query
(`IUserTaskPersistenceAdapter.QueryAsync(UserTaskPersistenceQuery)`) filters only on status, assignee and search and has
no cursor. `UserTaskQuery` is a `sealed record`, `EFCoreUserTaskRepository` is `sealed`, and `BuildQuery`,
`ApplyOrdering`, `ApplyCursor`, `CreateCursor`, `LoadAggregatesAsync` are all `private static`, so there is no
public seam to add a predicate.

### What maps natively, filter by filter

| Our filter | Native? |
|---|---|
| `workflow_definition_id` | Yes, `WorkflowDefinitionId` (single). |
| `instance_number` (one) | Yes, `Reference` = instance number (our tasks only, unindexed); or look up `elsa_instance_id` in `il_workflow.workflow_instances` and pass `WorkflowInstanceId` (indexed). |
| `stage_key` (one) | Yes, `TaskType = "configured-ticket:stage:" + key` (`TicketReview.StageTaskType`). Correction tasks have one shared type `configured-ticket:correction`, so "stage = X" never matches a correction task natively. |
| created from/to | **No.** |
| attribute filters | **No.** They resolve to a *set* of instance numbers, and there is no list filter to pass the set into. |

So "pre-filter instance numbers in our tables and pass them as correlation ids / instance ids" works only when the set
has exactly one element. Looping one Elsa query per instance and merging breaks the cursor and the total count;
filtering Elsa's page afterwards gives short or empty pages and a wrong total.

## 2. How Elsa pages and counts (what we must keep)

`EFCoreUserTaskRepository.QueryAsync`:

1. `records = BuildQuery(db, query)` - tenant, the filters above, then the **scope predicate**.
2. If `IncludeTotalCount`: `COUNT(*)` over `records` (the whole filtered set, scope included).
3. `ApplyCursor(ApplyOrdering(records))`, `Take(limit + 1)`; `hasMore = count > limit`.
4. `LoadAggregatesAsync(page)` - 6 more queries for candidates, snapshot members, exclusions, etc. for the page ids.
5. Next cursor = `CreateCursor(lastRow, sort)` = base64url of JSON `[sortValue, id]` (for `created`:
   `CreatedAt.ToString("O")`). Keyset paging: `created desc` is `ORDER BY CreatedAt DESC, Id` and the cursor
   predicate is `CreatedAt < c OR (CreatedAt = c AND Id > id)`.

`DefaultUserTaskManager.QueryAsync` then maps each `UserTask` with the public
`UserTaskModelMapper.ToSummaryAsync(task, actor, accessPolicy)` into `UserTaskQueryResultDto(items, nextCursor, total)`.

Any extra predicate that is **stable for the request** (a fixed id set, a date range) can be added to `records` before
step 2 without hurting either: the keyset cursor and the count are computed over the same filtered set. If attribute
values change between two page requests the set moves, which is the normal keyset-paging caveat, not a correctness bug.

### The scope predicate (must not be lost)

`BuildQuery` applies it from `UserTaskQueryScope` (built by `DefaultUserTaskAccessPolicy.CreateScopeAsync`; our
`TaskAccessPolicy` delegates list scopes to it unchanged):

- `ExcludeBlocking` -> `HealthSeverity != Blocking`.
- `All` / `NeedsAttention` need `IsManager`, else empty; `NeedsAttention` adds its own predicate.
- `Assigned`: `Assignee{Provider,Type,Id}` = subject.
- `Available`: unassigned, not terminal, not excluded (`UserTaskExclusions`), and the subject is a snapshot member
  (`UserTaskSnapshotMembers`) or a user/group candidate (`UserTaskCandidates`), depending on `MembershipResolutionMode`.
- `History`: terminal status and the subject has an event in `UserTaskEvents`.

About 35 lines of EF expressions over four tables. Re-writing them in our code means a second copy of an
authorization rule that Elsa can change in any upgrade.

## 3. Elsa's tables (same database, schema `Elsa`)

Elsa User Tasks uses the same connection string as our tables (`DependencyInjection.cs`:
`UseUserTasks(... UsePostgreSql(connectionString))`), default schema `Elsa`. Tables (confirmed in the dev DB):
`"Elsa"."UserTasks"`, `UserTaskCandidates`, `UserTaskSnapshotMembers`, `UserTaskExclusions`, `UserTaskEvents`,
`UserTaskOperations`, `UserTaskInvitations`, `UserTaskInvitationDeliveries`, `UserTaskGuestSessions`.

Useful `UserTasks` columns (PascalCase, quoted): `Id`, `TenantId`, `WorkflowDefinitionId`, `WorkflowInstanceId`,
`WorkflowInstanceReference`, `Reference`, `TaskType`, `TagsJson` (text, our override in
`UserTaskPostgreSqlModel`), `Status` (int), `Assignee{Provider,Type,Id}`, `HealthSeverity`, `CreatedAt`, `UpdatedAt`.
Indexes include `(TenantId, WorkflowInstanceId)`, `(TenantId, WorkflowDefinitionId)`, `(TenantId, CreatedAt)`,
`(TenantId, Status)`; **none on `Reference`, `WorkflowInstanceReference` or `TaskType`**.

Dev data check: of 403 rows, 81 have both `Reference` and `WorkflowInstanceReference` NULL (tasks not from a
correlated run), the other 322 have them equal. Joining on `WorkflowInstanceId = workflow_instances.elsa_instance_id`
(unique index on our side, indexed on Elsa's) is the more reliable and faster link than `Reference`.

## 4. Options

| | Option | Scope kept? | Cursor + total kept? | Cost / risk |
|---|---|---|---|---|
| A | Native only | yes | yes | Cannot do attribute filters, created range, or more than one instance. **Insufficient.** |
| B | Native query, then filter the page in memory | yes | **no** (short pages, wrong total) | Incorrect. |
| C | Own SQL over `"Elsa"."UserTasks"` incl. a re-written scope predicate, then load the page | only if the copy stays right | yes, if we re-implement Elsa's cursor | Duplicated authorization over 4 Elsa tables; breaks silently on upgrade. |
| D | **Run Elsa's own private `BuildQuery` / `ApplyOrdering` / `ApplyCursor` / `CreateCursor` / `LoadAggregatesAsync` (bound once by reflection), adding our predicates to the `IQueryable` before count and paging** | yes, Elsa's own code | yes, Elsa's own code and cursor format | Depends on private members of a pinned package; guarded by a startup check and a test. ~50 lines. |
| E | Ask Elsa upstream for list filters (`WorkflowInstanceIds`, `TaskTypes`, `CreatedFrom/To`) | yes | yes | Best long-term; not available in 3.10.3. |

## 5. Recommendation: option D, with a pre-filter on our tables

1. **Pre-filter in our DB** (`WorkFlowDbContext`, reusing `WorkflowInstanceInfra.Matching` for attribute filters):
   `workflow_instances` by tenant, `workflow_definition_id`, `instance_number`, attribute filters ->
   `List<string>` of `elsa_instance_id` (skip `NULL`, i.e. drafts). Skip this step when no instance-level filter is
   given. Empty set -> return an empty page without asking Elsa.
2. **Query Elsa's table with Elsa's code.** In `TaskInfra`, open a `UserTasksElsaDbContext` from the
   `Store<UserTasksElsaDbContext, UserTaskRecord>` the repo itself takes from DI, build the scope with
   `IUserTaskAccessPolicy.CreateScopeAsync(actor, kind)` (as `DefaultUserTaskManager.QueryAsync` does; `null` = no
   access), call `BuildQuery(db, query with { TenantId, Scope, WorkflowDefinitionId })` and add:
   - `ids.Contains(x.WorkflowInstanceId)` (Npgsql sends one array parameter, `= ANY(@ids)`, index-backed);
   - `TaskType == StageTaskType(stage_key)` natively, or `IN (...)` for several stages / to include corrections;
   - `CreatedAt >= from && CreatedAt < to` (the task's creation time; if the issue means the *instance's* created
     time, put it in step 1 on `workflow_instances.created_at` instead - clarify on the issue).
   Then do exactly what the repo's `QueryAsync` does: optional `CountAsync`, `ApplyCursor(ApplyOrdering(...))`,
   `Take(limit + 1)`, `LoadAggregatesAsync`, `CreateCursor`, and `UserTaskModelMapper.ToSummaryAsync` per item.
   The response keeps the `UserTaskQueryResultDto` shape and Elsa's cursor format, so clients see no change.
3. **Guard the private binding**: resolve the five `MethodInfo`s once into static delegates and throw at startup if
   any is missing (fail fast on an Elsa upgrade), plus one integration test in `ILWorkFlow.Tests` (a `.http` sample
   paging two pages with a filter and `include_total_count`). Mark it
   `shortcut: binds Elsa 3.10.3 private query helpers, replace with native list filters when Elsa adds them`.
4. In `swaggerPreview` (InMemory repo) the EF types are absent; fall back to the native `IUserTaskManager.QueryAsync`.

Cost of paging and total count under D: identical to today's, plus one pre-filter query when instance filters are
present. `COUNT(*)` now includes `= ANY(@ids)`; fine for thousands of ids. If one attribute filter can match
hundreds of thousands of instances, upgrade step 1 to a subquery (map a read-only keyless
`il_workflow.workflow_instances` view into the query instead of materialising the ids) - not needed now.

If binding private members is unacceptable, option C is the fallback, but then the scope predicate in section 2 is
ours to keep in sync with every Elsa upgrade; file option E upstream either way.
