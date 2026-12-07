# Stage 9: Elsa specifics

All Elsa wiring is in `ilworkflow.Infrastructure/DependencyInjection.cs` (`AddElsaEngine`, `AddTaskServices`). Packages: Elsa **3.10.3**.

## Elsa features used

| Feature | Call | Storage |
|---|---|---|
| Identity (users, roles, login tokens) | `UseIdentity`, `UseDefaultAuthentication` | PostgreSQL |
| Workflow definitions and versions | `UseWorkflowManagement` | PostgreSQL |
| Running workflows, bookmarks | `UseWorkflowRuntime` | PostgreSQL |
| REST API `/elsa/api/*` | `UseWorkflowsApi` | – |
| User tasks (inbox, claim, complete, audit) | `UseUserTasks` | PostgreSQL schema `UserTasks` |
| Flowchart execution | `UseFlowchart(UseTokenBasedExecution)` | – |
| HTTP feature | `UseHttp` | – |
| Our activities | `AddActivitiesFrom<TicketReview>()` (InitializeTicket, TicketReview, ParallelReview) | – |

Our own data (configurations) lives in schema `Application` (`ApplicationDbContext`).

## Workarounds still needed on 3.10.3

Each was re-tested by removing it during the 3.10 upgrade:

| Workaround | Where | Without it |
|---|---|---|
| Tags column mapping | `Persistence/UserTasks/UserTaskPostgreSqlModel.cs` | Elsa's migration makes `TagsJson` a text column, but Npgsql reads it as an array: starting any ticket fails |
| Keyword search returns 400 | `WorkflowRequestGuard.RejectKeywordSearch` | Elsa's search filters on tags, which PostgreSQL cannot translate: HTTP 500 |
| Scoped notification sink and resumer | `AddTaskServices` | Elsa registers them as singletons, which capture the root service provider |
| `SiblingTaskFinalizer` | `Workflows/SiblingTaskFinalizer.cs` | Tasks cancelled by a fork stay `Assigned` until the reconciliation worker runs |

Removed in the 3.10 upgrade (fixed upstream): the nullable-JSON repository decorator and an extra `AddActivitiesFrom<UserTask>()`.

## Upgrading Elsa

An Elsa upgrade can bring new migrations: add their changesets to `changelogs/elsa/` (see its README) and back up the database before running them; going back afterwards is not supported.
After an upgrade, re-test the table above, and resume a ticket that was created on the old version.
