# Stage 3: Submit a ticket

The requester calls `POST /api/v1/tickets` (`TicketsController` → `TicketService.StartAsync`). Try it with [Ticket-Workflow.http](../../Ticket-Workflow.http).

```http
POST /api/v1/tickets
{ "workflow_definition_id": "claims-v1", "correlation_id": "CLAIM-123", "attributes": { "claimAmount": 6000 } }
```

`attributes` is the ticket's business data. It is stored with every revision and shown on tasks; rules can route and assign on it.

## Checks before Elsa starts it

| Check | Failure |
|---|---|
| Signed in; no `tenant` claim (default organization only) | 401 / 403 |
| `StartTicketRequestValidator`: definition ID format, `attributes` is an object; body ≤ 1 MB | 400 / 413 |
| Permission `workflows/definitions:execute` | 403 |
| A **published** Elsa definition with this ID exists (this and the next two: `IWorkflowConfigurationService.GetPublishedAsync`) | 404 |
| It was created through `/api/v1/workflow-configurations` | 403 |
| Our row is `Ready` and `Frozen`, and the Elsa JSON hash matches | 409 |
| `TicketAttributesValidator`: only the version's declared attributes, each of its type, required ones present | 400 |

Then Elsa's `IWorkflowStarter` starts **exactly that definition version** (never a draft or a version published a moment
later) with input `requesterId` = the caller's user ID from the token (the body cannot set it) and `attributes`.

## Inside Elsa: `InitializeTicket` (first node)

1. Reads `requesterId` (it must be present; `TicketService` set it) and `attributes` (empty object if missing).
2. Writes the workflow **output** through `TicketState`:
   - `requesterId`
   - `attributes`, `attributeRevision = 1`, `attributeHistory = [{ revision: 1, attributes }]`
3. Completes; the flowchart follows `Done` → `stage_<start_stage>`.

The response is the ticket (`TicketResponse`): `data.id` is the **ticket ID** (workflow instance ID), and `sub_status` is `Suspended`
because the first stage is now waiting for a person (stage 4).
