---
labels: [wayfinder:grilling]
status: closed
assignee:
blocked-by: [08-supervisor-observer-capabilities]
---
# How do workflow supervisors and observers list their tasks?

## Question

Elsa's list query cannot be scoped per workflow without exposing every task in the tenant. Decide on a separate list (for example `GET /api/tasks?scope=supervised`) that queries each supervised or observed workflow by `WorkflowDefinitionId` and merges the results, versus only offering per-ticket task lists from the journey view. Also decide on paging across several workflows, and whether observers get a list at all.
