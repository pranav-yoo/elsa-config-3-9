# Stage 1: Configure a workflow

A configurator describes the stages in JSON. The API validates it and **compiles** it into a normal Elsa flowchart.
Try it with [Workflow-Configuration.http](../../Workflow-Configuration.http).

## Endpoints (`WorkflowConfigurationController`, policy `WorkflowConfigurator`)

| Request | Code path | Notes |
|---|---|---|
| `POST /api/workflow-configurations` | `SaveAsync` | Create or update a draft (see the table below) |
| `POST /api/workflow-configurations/get` | `GetAsync` | Body `{ workflow_definition_id, workflow_version? }`. Without a version you get the latest. |
| `POST /api/workflow-configurations/{id}/versions/{v}/validate` | `ValidateAsync` | Re-runs the validator (users and roles may have changed) |

| Body contains | Result |
|---|---|
| `configuration` only | New definition with an Elsa-generated ID, version 1 |
| `workflow_definition_id` + `configuration` | New definition with that ID (409 if it already exists) |
| `workflow_definition_id` + `workflow_version` + `configuration` | Update that draft (409 if published) |

The policy needs permission `workflows/definitions:write` (`PermissionChecks.IsConfigurator`). Unknown JSON fields return 400 (`[JsonUnmappedMemberHandling(Disallow)]`).

## The setup JSON (`ilworkflow.Contracts/WorkflowConfigurations/Model`)

```json
{
  "name": "Expense claim",
  "start_stage": "A",
  "supervisors": ["<userId>"],
  "stages": [
    { "key": "A", "title": "Initial review",
      "assignment": { "policy": "Bucket", "members": ["<userId>", "<userId>"] },
      "actions": [
        { "key": "APPROVE", "destinations": [{ "kind": "Stage", "stage_key": "B" }] },
        { "key": "REJECT", "destinations": [{ "kind": "Correction", "stage_key": "A" }], "require_reason": true }
      ] },
    { "key": "B", "title": "Final approval",
      "assignment": { "policy": "Specific", "members": ["<userId>"] },
      "actions": [ { "key": "APPROVE", "destinations": [{ "kind": "End" }] } ] }
  ]
}
```

| Type | Meaning |
|---|---|
| `WorkflowSetup` | Name, start stage, stages, optional supervisors |
| `StageDefinition` | Key, title, `Assignment`, `Actions`, optional `Join` (only for a stage where parallel branches meet: stage 6) |
| `AssignmentDefinition` | `Bucket` (all members see it, one claims) or `Specific` (one owner: `user_id`, or the only member) |
| `StageAction` | A button: `key`, optional `label`, `destinations`, `require_reason`. Two or more destinations = a fork (`IsFork`) |
| `Destination` | `Stage` + key, `Correction` + key (back to requester, then that stage), or `End` |

## What `SaveAsync` does, step by step (`WorkflowConfigurationService`)

1. `SaveConfigurationRequestValidator`: configuration present, `workflow_definition_id` well-formed, a version needs an ID.
2. `WorkflowConfigurationValidator`: the business rules (below). Runs **before** touching Elsa, so a bad request leaves nothing behind.
3. Opens a database transaction.
4. Either `OpenDraftAsync` (version given: advisory-lock the definition, re-read the row, refuse if `Frozen` or published in Elsa, `Revision++`)
   or `CreateDefinitionAsync` (lock the ID, 409 if it exists, `publisher.NewAsync()`).
5. Fills the Elsa definition: name, `MaterializerName = "Json"`, `StringData = WorkflowDefinitionBuilder.Build(setup)`, inputs (`attributes`, `requesterId`) and outputs (see stage 7).
6. `publisher.SaveDraftAsync`: Elsa stores the draft.
7. Updates our row (`WorkflowConfiguration`): Elsa IDs/version, the setup JSON, the SHA-256 `DefinitionHash` of the stored Elsa JSON, `Ready = false`.
8. Saves and commits.

**Why the lock?** `pg_advisory_xact_lock(hash(definitionId))` makes two saves of the same definition run one after another, even on different servers. The lock is released at commit.

**Why the hash?** At publish and at ticket start, the stored Elsa JSON is hashed again; a mismatch means someone edited the definition outside this API (409).

## The validator rules (`WorkflowConfigurationValidator`)

| Method | Checks |
|---|---|
| (constructor) | Name 1–200 chars; at least one stage; no null stages |
| `CheckStageKeys` | Key pattern `^[A-Za-z][A-Za-z0-9_]{0,63}$`, a title, no duplicates, start stage exists |
| `CheckActions` | ≥1 action; unique keys (case-insensitive); key pattern `^[A-Z][A-Z0-9_]{0,39}$`; `RESUBMIT` reserved; ≥1 valid destination, no duplicates; a fork's destinations are all `Stage` |
| `CheckForks` | See stage 6 |
| `CheckAssignmentsAsync` | Policy and members present; no duplicate members; every member has the `Approver` role; `Specific` has an owner who is a member |
| `CheckSupervisorsAsync` | No duplicates; each has the `workflow_supervisor` role |

Role checks call `IApproverDirectory.HasRoleAsync`, implemented by `ApproverDirectory` (reads Elsa Identity).

## How the flowchart is built (`WorkflowDefinitionBuilder`)

| Node ID | Elsa type | Made for |
|---|---|---|
| `initialize` | `Tickets.InitializeTicket` | Always; the start node |
| `end` | `Elsa.End` | Always |
| `stage_<key>` | `Tickets.TicketReview` | Every stage that is not a fork branch |
| `correction_<from>_<resumeAt>` | `Tickets.TicketReview` (correction = true) | Each distinct Correction destination (shared by buttons) |
| `fork_<stage>_<action>` | `Tickets.ParallelReview` (branches inside it) | Each fork button |

Connections use **port names**: `initialize:Done`, `stage_A:APPROVE` (the button key), `correction_…:Resubmit`, `fork_…:Continue` and `fork_…:End`.
Every review node carries the whole setup as a literal input (`configurationJson`), the **snapshot**.

Example for the JSON above:

```
initialize ──Done──► stage_A ──APPROVE──► stage_B ──APPROVE──► end
                        └──REJECT──► correction_A_A ──Resubmit──► stage_A
```

## Response

`{ trace_id, status_code, messages, data: { workflow_definition_id, workflow_version, revision, is_published, configuration } }`.
`revision` grows on every save and publish; `is_published` is the row's `Ready` flag.
