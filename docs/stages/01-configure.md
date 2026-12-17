# Stage 1: Configure a workflow

A configurator describes the stages in JSON. The API validates it and **compiles** it into a normal Elsa flowchart.
Try it with [Workflow-Configuration.http](../../Workflow-Configuration.http).

## Endpoints (`WorkflowConfigurationController`, policy `WorkflowConfigurator`)

| Request | Code path | Notes |
|---|---|---|
| `POST /api/v1/workflow-configurations` | `SaveAsync` | Create or update a draft (see the table below) |
| `POST /api/v1/workflow-configurations/get` | `GetAsync` | Body `{ workflow_definition_id, workflow_version? }`. Without a version you get the latest. |
| `POST /api/v1/workflow-configurations/validate` (`{workflow_definition_id, workflow_version}`) | `ValidateAsync` | Re-runs the validator (users and roles may have changed) |

| Body contains | Result |
|---|---|
| `configuration` only | New definition with an Elsa-generated ID, version 1 |
| `workflow_definition_id` + `configuration` | New definition with that ID (409 if it already exists) |
| `workflow_definition_id` + `workflow_version` + `configuration` | Update that draft (409 if published) |

The policy needs permission `workflows/definitions:write` (`Caller.IsConfigurator`). Unknown JSON fields return 400 (`[JsonUnmappedMemberHandling(Disallow)]`).

## The setup JSON (`ILWorkFlow.Contracts/WorkflowConfigurations/Model`)

```json
{
  "start_stage": "A",
  "monitor_groups": ["<groupId>"],
  "requester_groups": ["<groupId>"],
  "stages": [
    { "stage_key": "A", "stage_title": "Initial review",
      "assignment": { "policy": "Bucket", "groups": ["<groupId>"] },
      "actions": [
        { "action_key": "APPROVE", "kind": "Stage", "stage_keys": ["B"] },
        { "action_key": "REJECT", "kind": "Correction", "stage_keys": ["A"], "require_reason": true }
      ] },
    { "stage_key": "B", "stage_title": "Final approval",
      "assignment": { "policy": "Specific", "groups": ["<groupId>"] },
      "actions": [ { "action_key": "APPROVE", "kind": "End" } ] }
  ]
}
```

| Type | Meaning |
|---|---|
| `WorkflowSetup` | Start stage, stages, optional `monitor_groups` and `requester_groups` |
| `StageDefinition` | Key, title, `Assignment`, `Actions`, optional `Join` (only for a stage where parallel branches meet: stage 6) |
| `AssignmentDefinition` | `Groups` (member group ids) and a policy: `Bucket`, `Specific` (a matching rule assigns its `assign_to` user, a member of the groups), `RoundRobin`, `BestAvailable` |
| `StageAction` | A button: `action_key`, optional `action_label`, a route (`kind` + `stage_keys`), `require_reason`, optional `rules` (conditional routes). Two or more stage keys = a fork (`IsFork()`) |
| `Destination` | `Stage` + key, `Correction` + key (back to requester, then that stage), or `End` |

## What `SaveAsync` does, step by step (`WorkflowConfigurationService`)

1. `SaveConfigurationRequestValidator`: configuration present, `workflow_definition_id` well-formed, a version needs an ID.
2. `WorkflowConfigurationValidator`: the business rules (below). Runs **before** touching Elsa, so a bad request leaves nothing behind.
3. Opens a database transaction.
4. Either `OpenDraftAsync` (version given: advisory-lock the definition, re-read the row, refuse if `Frozen` or published in Elsa, `Revision++`)
   or `CreateDefinitionAsync` (lock the ID; a new ID gets `publisher.NewAsync()`, an existing one `NextVersionAsync`:
   409 while the latest version is a draft, else `publisher.GetDraftAsync` opens the next version).
5. Fills the Elsa definition: name (= the definition ID), `MaterializerName = "Json"`, `StringData = WorkflowDefinitionBuilder.Build(setup)`, inputs (`attributes`, `requesterId`) and outputs (see stage 7).
6. `publisher.SaveDraftAsync`: Elsa stores the draft.
7. Updates our row (`WorkflowConfiguration`): Elsa IDs/version, the setup JSON, the SHA-256 `DefinitionHash` of the stored Elsa JSON, `Ready = false`.
8. Saves and commits.

**Why the lock?** `pg_advisory_xact_lock(hash(definitionId))` makes two saves of the same definition run one after another, even on different servers. The lock is released at commit.

**Why the hash?** At publish and at ticket start, the stored Elsa JSON is hashed again; a mismatch means someone edited the definition outside this API (409).

## The validator rules (`WorkflowConfigurationValidator`)

| Method | Checks |
|---|---|
| (constructor) | At least one stage; no null stages |
| `CheckAttributes` | The derived attributes (from `attr_config_version_id`): unique keys in stage-key format and a known `type` |
| `CheckStageKeys` | Key pattern `^[A-Za-z][A-Za-z0-9_]{0,63}$`, a title, no duplicates, start stage exists |
| `CheckActions` | ≥1 action; unique keys (case-insensitive); key pattern `^[A-Z][A-Z0-9_]{0,39}$`; `RESUBMIT` reserved; a valid route for the action and each rule (`Stage` 1+ existing stages, `Correction` exactly 1, `End` none); rule conditions name the workflow's attributes (applicable_in_workflow) with values of their type, ordered operators only on Number/Date; enum values listed by name when wrong |
| `CheckForks` | See stage 6 |
| `CheckAssignments` | A known policy; at least one group, none twice; rules only with `Specific`, each with conditions and an `assign_to` user |
| `CheckGroupsExistAsync` | Every group the setup names (stage groups, observer and supervisor groups) exists and is not deleted |
| `CheckRuleUsersAsync` | A rule's `assign_to` user is a member of that stage's groups and has the `Approver` role |

Group checks call `IMemberGroups.UnknownAsync`, implemented by `MemberGroups` (reads `ilworkflow.member_groups`).

## How the flowchart is built (`WorkflowDefinitionBuilder`)

| Node ID | Elsa type | Made for |
|---|---|---|
| `initialize` | `Tickets.InitializeTicket` | Always; the start node |
| `end` | `Elsa.End` | Always |
| `stage_<key>` | `Tickets.TicketReview` | Every stage that is not a fork branch |
| `correction_<from>_<resumeAt>` | `Tickets.TicketReview` (correction = true) | Each distinct Correction route (shared by buttons) |
| `fork_<stage>_<action>` | `Tickets.ParallelReview` (branches inside it) | Each fork button |

Connections use **port names**: `initialize:Done`, `stage_A:APPROVE` (the button key), `stage_A:APPROVE:rule1` (an action rule), `correction_…:Resubmit`, `fork_…:Continue` and `fork_…:End`.
Every review node carries the whole setup as a literal input (`configurationJson`), the **snapshot**.

Example for the JSON above:

```
initialize ──Done──► stage_A ──APPROVE──► stage_B ──APPROVE──► end
                        └──REJECT──► correction_A_A ──Resubmit──► stage_A
```

## Response

`{ trace_id, status_code, messages, data: { workflow_definition_id, workflow_version, revision, is_published, configuration } }`.
`revision` grows on every save and publish; `is_published` is the row's `Ready` flag.
