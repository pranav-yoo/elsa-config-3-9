---
labels: [wayfinder:research]
status: open
assignee:
blocked-by: []
---
# Can Elsa's task access policy be extended per workflow?

## Question

Can DefaultUserTaskAccessPolicy be decorated so AuthorizeAsync(task, actor, operation) grants Assign/Release/... and ReadSummary/ReadProtected based on task.WorkflowDefinitionId? What does it return, which endpoints/manager calls go through it (including IUserTaskManager used by our TasksController), and can CreateScopeAsync plus UserTaskQuery.WorkflowDefinitionId give a 'tasks of my supervised workflows' list without a custom query?
