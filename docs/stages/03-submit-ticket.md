# Stage 3: Submit a workflow instance

The requester raises a workflow instance with `POST /api/v1/workflow-instances/save` (`WorkflowInstancesController` →
`WorkflowInstanceService.SaveAsync`). A DRAFT only stores data; the first SUBMIT starts the Elsa instance. Try it with
[Ticket-Workflow.http](../../Ticket-Workflow.http).

```http
POST /api/v1/workflow-instances/save
{ "save_type": "SUBMIT", "workflow_definition_id": "claims-v1",
  "data": [ { "section_code": "CLAIM", "attributes": [ { "attribute_key": "claimAmount", "attribute_value": 6000 } ] } ] }
```

`data` follows the attribute configuration version the published workflow pairs with; the instance owns it (our tables),
and Elsa gets a routing copy of the workflow's attributes.

## Checks before Elsa starts it

| Check | Failure |
|---|---|
| Signed in; no `tenant` claim (default organization only) | 401 / 403 |
| `SaveInstanceRequestValidator`: save type, definition ID or instance number, row version; body ≤ 1 MB | 400 / 413 |
| The caller may raise this workflow (`WorkflowAccess.CanRaise`: execute permission and requester groups) | 403 |
| A **published** Elsa definition with this ID exists (`IWorkflowConfigurationService.GetPublishedAsync`) | 404 |
| It was created through `/api/v1/workflow-configurations`; our row is `Ready` and `Frozen`, and the Elsa JSON hash matches | 403 / 409 |
| `InstanceDataValidator`: sections and keys of the attribute configuration, mandatory values on SUBMIT | 400 |
| `TicketAttributesValidator`: the workflow's routing attributes, each of its type | 400 |

Then Elsa's `IWorkflowStarter` starts **exactly that definition version** with input `requesterId` = the caller's user ID
from the token and the routing attributes; the instance number is the Elsa correlation id.

## Inside Elsa: `InitializeTicket` (first node)

1. Reads `requesterId` (it must be present; the first submit set it) and `attributes` (empty object if missing).
2. Writes the workflow **output** through `TicketState`:
   - `requesterId`
   - `attributes`, `attributeRevision = 1`, `attributeHistory = [{ revision: 1, attributes }]`
3. Completes; the flowchart follows `Done` → `stage_<start_stage>`.

The response is the ticket (`TicketResponse`): `data.id` is the **ticket ID** (workflow instance ID), and `sub_status` is `Suspended`
because the first stage is now waiting for a person (stage 4).
