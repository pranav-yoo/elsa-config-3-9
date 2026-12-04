# Stage 7: Finish and read a ticket

## Finishing

A button with `{ "kind": "End" }` (or a fork that ends) leads to the `end` node (`Elsa.End`). Elsa marks the instance
**Finished**. The business result is the last pressed key, in output `lastDecision` (for example `APPROVE` or `REJECT`).

## Reading

```http
GET  /api/v1/tickets/{ticketId}          → status, sub_status and the ticket output below (`TicketService`, mapped by `TicketState.ToResponse`)
GET  /api/v1/tickets/{ticketId}/journal  → every step Elsa recorded (IWorkflowExecutionLogStore), oldest first; skip/take
GET  /api/v1/tasks/{taskId}/events       → the audit trail of one task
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

`GET /api/v1/tickets/{id}` returns a ticket only when this returns true (otherwise 404). The checks, in order:

1. The instance exists and belongs to the caller's organization (otherwise 404, never 403, so IDs are not confirmed).
2. Global supervisors (`PermissionChecks.IsSupervisor`) → yes.
3. The requester → yes.
4. A member of the version's `supervisor_groups` or `observer_groups` (from the user's `groups` claims) → yes.
5. Anyone who has, could claim, or once handled one of its tasks → yes. This asks Elsa's task repository with the
   user's own scope and `Limit = 1`; it never loads all tasks.
