---
labels: [wayfinder:grilling]
status: closed
assignee:
blocked-by: [01-elsa-live-group-candidates,04-contract-shape]
---
# Which assignment policies use Live groups and which expand to users?

## Question

Bucket fits Elsa Live group candidates natively; RoundRobin, BestAvailable and Specific need a concrete user, so they must expand the group (EnumerateGroupMembersAsync) at task creation. Confirm the split and what a released task falls back to.
