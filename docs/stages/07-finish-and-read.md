# Stage 7: Finish and read a ticket

## Finishing

A button with `{ "kind": "End" }` (or a fork that ends) leads to the `end` node (`Elsa.End`). Elsa marks the instance
**Finished**. The business result is the last pressed key, in output `lastDecision` (for example `APPROVE` or `REJECT`).

## Reading

```http
POST /api/v1/workflow-instances/get      → the instance: status, current stage, submitted and draft data
POST /api/v1/workflow-instances/history  → every submit, action and cancel, oldest first (our audit)
GET  /api/v1/instance-management/tasks/{taskId}/events       → the audit trail of one task
```

Workflow output (written through `TicketState`):

| Key | Meaning |
|---|---|
| `requesterId` | Who submitted it (from the token) |
| `currentStage` | The stage whose task was opened most recently |
| `lastDecision` | The last button pressed on a review task |
| `attributes` | Current business data |
| `attributeRevision` | 1, then +1 per resubmit |
| `attributeHistory` | Every revision: `[{ revision, attributes }]` |

## Who may read an instance: `WorkflowAccessService.CanReadInstanceAsync`

`POST /api/v1/workflow-instances/get` returns a started instance to anyone but its creator and configurators only when this returns true (otherwise 404). The checks, in order:

1. The instance exists and belongs to the caller's organization (otherwise 404, never 403, so IDs are not confirmed).
2. `WorkflowAccess.CanRead` (pure, unit tested in `WorkflowAccessTests`): configurators, the requester, or a member of
   the version's `monitor_groups` (from the user's `groups` claims) → yes. The same module answers who may raise
   (`CanSubmit`, `CanRaise`) and list (`CanListAll`, `IsMonitor`) instances.
3. Anyone who has, could claim, or once handled one of its tasks → yes. This asks Elsa's task repository with the
   user's own scope and `Limit = 1`; it never loads all tasks.
