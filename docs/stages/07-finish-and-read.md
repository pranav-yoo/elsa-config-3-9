# Stage 7: Finish and read a ticket

## Finishing

A button with `{ "kind": "End" }` (or a fork that ends) leads to the `end` node (`Elsa.End`). Elsa marks the instance
**Finished**. The business result is the last pressed key, in output `lastDecision` (for example `APPROVE` or `REJECT`).

## Reading

```http
GET  /elsa/api/workflow-instances/{ticketId}            → workflowState.output, status, subStatus
POST /elsa/api/workflow-instances/{ticketId}/journal    → every activity that ran (the ticket's journey)
GET  /api/tasks/{taskId}/events                         → the audit trail of one task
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

`WorkflowRequestGuard` lets ordinary users read **one** instance (`GET /elsa/api/workflow-instances/{id}`) or its journal,
and only when this returns true; listing or administering instances is for supervisors. The checks, in order:

1. The instance exists and belongs to the caller's organization (otherwise 404, never 403, so IDs are not confirmed).
2. Global supervisors (`PermissionChecks.IsSupervisor`) → yes.
3. The requester → yes.
4. A user listed in the version's `supervisors` → yes.
5. Anyone who has, could claim, or once handled one of its tasks → yes. This asks Elsa's task repository with the
   user's own scope and `Limit = 1`; it never loads all tasks.
