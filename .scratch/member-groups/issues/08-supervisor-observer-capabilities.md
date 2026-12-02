---
labels: [wayfinder:grilling]
status: open
assignee:
blocked-by: [02-elsa-access-policy-seam,04-contract-shape]
---
# Exactly what may a workflow supervisor and an observer do?

## Question

Map each role to Elsa UserTaskAccessOperation values (supervisor: Assign, Release, Cancel?, UpdateScheduling?; observer: ReadSummary, ReadProtected) plus ticket/journal read in WorkflowAccessService. Is the set fixed ('generic') or configurable per workflow? Confirm neither may Complete on someone's behalf.
