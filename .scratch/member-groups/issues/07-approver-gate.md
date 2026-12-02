---
labels: [wayfinder:grilling]
status: closed
assignee:
blocked-by: [01-elsa-live-group-candidates]
---
# Does the Approver role still gate who may review?

## Question

With Live group candidates Elsa lets any group member claim, without our Approver-role check in AssignmentResolver. Drop the gate (group membership is the gate), or enforce it through AuthorizeAsync(Claim/Complete)?

> Note from "How do Elsa live group candidates behave end to end?": Elsa itself already requires the `user-tasks:claim`
> permission to claim, and only the Approver role grants it today. That permission may be the gate, with no custom check.
