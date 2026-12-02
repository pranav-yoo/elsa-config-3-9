---
labels: [wayfinder:research]
status: closed
assignee:
blocked-by: []
---
# Can Elsa's task access policy be extended per workflow?

## Question

Can DefaultUserTaskAccessPolicy be decorated so AuthorizeAsync(task, actor, operation) grants Assign/Release/... and ReadSummary/ReadProtected based on task.WorkflowDefinitionId? What does it return, which endpoints/manager calls go through it (including IUserTaskManager used by our TasksController), and can CreateScopeAsync plus UserTaskQuery.WorkflowDefinitionId give a 'tasks of my supervised workflows' list without a custom query?

## Resolution

Findings: [research/02-elsa-access-policy-seam.md](../research/02-elsa-access-policy-seam.md) (decompiled Elsa 3.10.3).
Yes, with one scoped decorator: `DefaultUserTaskAccessPolicy` is public but sealed (singleton, no deps), so wrap it like
the existing `IUserTaskWorkflowResumer` decorator. `IUserTaskManager` calls `AuthorizeAsync` for every single-task read and
command, so per-task grants (Assign/Release for supervisors, ReadSummary/ReadProtected for observers) need no other change.
The decorator must re-apply tenant/guest/blocking checks, because Elsa's permission check runs before the role check.
Release is assignee-only by default, even for managers. Lists are not covered: `QueryAsync` uses only `CreateScopeAsync`,
which cannot see the query, so a "my supervised workflows" list is one small service method per workflow id (indexed
`WorkflowDefinitionId`), and the decorator must never return a manager scope (that would expose every task in the tenant).
`AuthorizeAsync` runs about 8 times per listed row, so cache the group lookups per request.
