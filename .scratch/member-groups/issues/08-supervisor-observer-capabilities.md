---
labels: [wayfinder:grilling]
status: closed
assignee:
blocked-by: [02-elsa-access-policy-seam,04-contract-shape]
---
# Exactly what may a workflow supervisor and an observer do?

## Question

Map each role to Elsa UserTaskAccessOperation values (supervisor: Assign, Release, Cancel?, UpdateScheduling?; observer: ReadSummary, ReadProtected) plus ticket/journal read in WorkflowAccessService. Is the set fixed ('generic') or configurable per workflow? Confirm neither may Complete on someone's behalf.

> From "Can Elsa's task access policy be extended per workflow?": Elsa's Release is assignee-only, even for managers, so a
> supervisor's "release" is a grant we add. The lookup key is the logical `WorkflowDefinitionId`, not the version id that
> today's `supervisors` check uses.
