# Stage 3: Submit a ticket

The requester calls **Elsa's own** endpoint; there is no custom "create ticket" endpoint.
Try it with [Ticket-Workflow.http](../../Ticket-Workflow.http).

```http
POST /elsa/api/workflow-definitions/{workflow_definition_id}/execute
{ "correlationId": "CLAIM-123", "input": { "attributes": { "claimAmount": 6000 } } }
```

`attributes` is the ticket's business data. It is stored with every revision and shown on tasks, but the workflow does not interpret it.

## Before Elsa sees it: `WorkflowRequestGuard.PrepareExecuteAsync`

| Check | Failure |
|---|---|
| Signed in (`RequireUser`) | 401 |
| No `tenant` claim (default organization only) | 403 |
| Method is POST | 400 |
| Permission `workflows/definitions:execute` | 403 |
| A **published** Elsa definition with this ID exists | 404 |
| It was created through `/api/workflow-configurations`; otherwise only supervisors may run it, unchanged | 403 |
| Our row is `Ready` and `Frozen`, and the Elsa JSON hash matches | 409 |
| Body ≤ 1 MB, valid JSON object, no duplicate keys (`ReadJsonObjectAsync`) | 413 / 400 |
| `ExecuteRequestValidator`: only `input`, `correlationId`, `name`, `versionOptions`; `input` holds only `attributes` (+ `requesterId`); `attributes` is an object | 400 |
| `input.requesterId`, if sent, equals the caller's own user ID | 403 |

Then the body is **rewritten**:

```json
{ "correlationId": "...",
  "input": { "requesterId": "<from the token>", "attributes": { ... } },
  "versionOptions": <exactly this row's version> }
```

So the requester always comes from the token, and the ticket runs exactly the published version this row describes, never a draft
or a version published a moment later. After the request the guard restores the original body stream.

## Inside Elsa: `InitializeTicket` (first node)

1. Reads `requesterId` (it must be present; the guard set it) and `attributes` (empty object if missing).
2. Writes the workflow **output** through `TicketState`:
   - `requesterId`
   - `attributes`, `attributeRevision = 1`, `attributeHistory = [{ revision: 1, attributes }]`
3. Completes; the flowchart follows `Done` → `stage_<start_stage>`.

The execute response is Elsa's: `workflowState.id` is the **ticket ID** (workflow instance ID), and `subStatus` is `Suspended`
because the first stage is now waiting for a person (stage 4).
