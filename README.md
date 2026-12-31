# Configurable ticket approvals with Elsa 3.10

An approval workflow API. A configurator describes the stages of a workflow in JSON; the API turns that JSON
into a normal **Elsa 3.10** flowchart. Elsa then runs the tickets, stores them in PostgreSQL and creates the
user tasks (inbox items with buttons such as Approve / Reject).

## Projects

| Project | What it contains |
|---|---|
| ILWorkFlow.Contracts | The public shape of the API: request/response records plus the workflow model inside them (`WorkflowSetup`, `StageDefinition`, `StageAction`, ...). No dependencies. |
| ILWorkFlow.Application | One service per feature (`Services/`) and its validators (`Validator/<Feature>/`). Reaches storage and Elsa only through Infrastructure's `I*Infra` interfaces. |
| ILWorkFlow.Infrastructure | Everything Elsa and PostgreSQL: the `*Infra` classes, flowchart builder, custom activities and the rules they run, EF Core, Elsa Identity (stores users and roles), the company-token authentication. |
| ILWorkFlow.API | `Program.cs`, controllers, middleware, settings. |
| ILWorkFlow.UnitTests | Fast tests (no server, no database): `dotnet test ILWorkFlow.UnitTests`. |
| ILWorkFlow.Tests | Live API tests: configuration versions and every sample .http file, end to end (need a running API, PostgreSQL and the Authentication.http users). |

### Where things live

```
ILWorkFlow.Contracts/
  WorkflowConfigurations/   Model/ (WorkflowSetup, StageDefinition, StageAction, ...), Requests/, Responses/
  WorkflowInstances/ Tasks/ Tickets/ Users/ Roles/ Groups/
  SharedContracts/ Common/ Enums/ WorkFlow/   office files (Result, DomainException, ErrorCode, attribute contracts)
ILWorkFlow.Application/
  Services/                 WorkflowConfiguration-, WorkflowInstance-, Ticket-, Task-, User-, Role-, GroupService
  Interface/                IWorkflowConfigurationService
  Validator/<Feature>/      FluentValidation validators
  DependencyInjection.cs    AddApplication()
ILWorkFlow.Infrastructure/
  Services/ + Interface/    the *Infra classes the services call (EF rows, Elsa calls), AttributeConfigurationLookup
  Workflows/                WorkflowDefinitionBuilder (setup -> Elsa flowchart), Activities/, Rules/ (what Elsa runs), TicketFormProvider
  Persistence/              WorkFlowDbContext, Entities/, UserTasks/ (PostgreSQL fixes); tables come from changelog-files/
  Authentication/ Authorization/ Identity/ Groups/ Common/
  DependencyInjection.cs    AddInfrastructure(): Elsa engine, database, Infras, identity
ILWorkFlow.API/
  Controller/ Common/ (ApiResultHelper) Middleware/ (error handling, AddApi, dev database)
```

Dependencies: API → Application → Infrastructure → Contracts, as in the office solution (API also references Infrastructure and Contracts). Contracts has no dependencies; the rules Elsa runs live in Infrastructure/Workflows/Rules and are unit-tested without a database;
Application services call Infrastructure through `Infrastructure/Interface`. Copying into the office solution: see [MIGRATION.md](MIGRATION.md). Package versions live in each `.csproj`
(all Elsa packages on 3.10.3); shared project settings in `Directory.Build.props`.
New here? Start with the [guided tour](docs/GUIDED-TOUR.md), then the [stage-by-stage code reference](docs/stages/README.md): it follows one ticket from configuration to the end and names
the class and method behind every step. See also the [architecture notes](docs/ARCHITECTURE.md) and the [developer guide](docs/DEVELOPER-GUIDE.md).

## Start

```powershell
dotnet build ILWorkFlow.slnx
# First setup only:
pwsh -NoProfile -ExecutionPolicy Bypass -File ./Setup.ps1
dotnet run --project ILWorkFlow.API --launch-profile http
```

Open http://localhost:5000/swagger. Development uses PostgreSQL on localhost:5432, database `ilworkflow`, user `postgres`.
Create that database yourself and run `changelog-files/*.sql`: the API creates and migrates nothing except Elsa's own tables.
Put the database password and `Identity:Admin:Password` in user secrets (`UserSecretsId` `ilworkflow-elsa-local`; `Setup.ps1` does it).

The API always needs PostgreSQL.

**Audit through Kafka (optional).** By default (`"Kafka": { "Enabled": false }`) every step's audit row (`stage_submissions`)
and a submit's search rows (`instance_search_index`) are written in the same transaction as the step. With `Enabled: true` the
API publishes one message per step after Elsa answers (topic `Kafka:Topic`, key = instance number, so one instance's steps stay
in order) and the background consumer `AuditConsumer` writes those rows; until it does, history and attribute filters may miss
the newest step. When Kafka cannot be reached the API writes them itself (logged), so nothing is lost, and a message delivered
twice is stored once (unique `instance_number`, `row_version`). Extra client settings (SASL and so on) go under `Kafka:Client`
in `Confidential.json` or user secrets. An office that consumes the topic elsewhere can delete `AuditConsumer.cs` and its
registration.

## How a workflow instance flows

```
1. Configurator  POST /api/v1/workflow-configurations                   save a draft (validated, compiled to an Elsa flowchart)
2. Configurator  POST /api/v1/workflow-configurations/publish           { "workflow_definition_id": "...", "workflow_version": 1 }
3. Requester     POST /api/v1/workflow-instances/save                    { "save_type": "SUBMIT", "workflow_definition_id": "...", "data": [...] }
4. Approver      POST /api/v1/instance-management/tasks                  { "scope": "Available" }: tasks with instance_number and dashboard attributes
5. Approver      POST /api/v1/instance-management/tasks/claim            { "task_id", ... }, then POST /api/v1/instance-management/actions
                                                                         { "instance_number": "...", "action_key": "APPROVE", "row_version": n }
6. Participant   POST /api/v1/workflow-instances/get | /history          status COMPLETED; the history lists every submit and action
```

Dashboards: `POST /api/v1/dashboard-layouts/save|get` orders a workflow's `for_dashboard` attributes (per attribute
configuration version, saved only once it is ACTIVE); `POST /api/v1/instance-management/dashboard-count` (`{workflow_definition_id}`, optional) counts
one row per workflow with `available`, `pending`, `running` and `completed`, all counting instances. `available` (a task in
one's bucket nobody holds, null when the role cannot claim) and `pending` (a task one holds) are always the caller's own. `running` is open and not
waiting for the caller: raised by them or with a task they completed, and anyone's in the workflows they monitor (a configurator: every
workflow); `completed` is the same, finished. An instance waiting for the caller is never also running. Drafts and
cancelled instances count nowhere. The lists behind them: `POST .../tasks` (scope `Available`, `Pending`, `Running`, `Completed`, or `All` for all of them together, cancelled ones too; always one row per instance)
and `POST /api/v1/workflow-instances/search` with `status` `OPEN` or `COMPLETED` (`mine: true` for one's own). `POST /api/v1/instance-management/task-filters` (`{workflow_definition_id}`) lists what
the task list can filter and sort on: scopes, statuses, every sort key and the searchable attributes (from the published attribute
configuration). A filter is `{attribute_key, value}`: a number matches exactly, text matches any part of the value (any case), a date or Dropdown its whole value or code
(`domain_values` in task-filters, `[]` until the office fills them). `sort_by` is `created_at` or `updated_at` (the instance's) or
a searchable attribute, `sort_order` `Asc` (default) or `Desc` (task-filters lists both); instances without a value come last, newest
instance first breaks ties and is the order without `sort_by`. `created_from`/`created_to` are dates (inclusive, UTC) on the day the instance was raised
(scope and status are enums: `Pending`, `Assigned`, ...; case is ignored on input). The task list's `scope` is `Available`,
`Pending` (default), `Running`, `Completed` or `All`: each lists exactly what the caller's dashboard count of that name counts, so `Available` and `Pending` are always one's own; `mine: true` limits `Running` and `Completed` to one's own too (one row per instance, read from our `workflow_instances`, showing its open task, one's own first, or its last one once it ended; `status` `Completed` or `Cancelled` means the whole instance). `POST /api/v1/instance-management/cancel` ends a whole instance
(configurators, and monitors whose role may cancel).

`attributes` is the ticket's business data (for example `{ "claimAmount": 6000 }`). It is stored with every revision and
shown on tasks. Only the workflow's attributes (see `attributes` below) are sent to Elsa. Elsa's status `Finished` means the ticket ended; `last_decision`
is the action key that ended it (for example `APPROVE` or `REJECT`).

Elsa's own REST API (`/elsa/api`) is not offered: everything goes through `/api/v1`.

## Authentication

The company gateway checks every token; this API only finds out **who** is calling:

```
Authorization: Bearer <company token>  →  its "email" claim  →  the Elsa user whose name is that email  →  id, role, permissions, groups
```

- The claim name is `UserTokenAuthentication.EmailClaim` (`"email"`). If the company token names it differently, change
  that one constant.
- No user with that email: 401. Roles, permissions and groups always come from that user; other claims in the token
  (roles, "admin") are ignored.
- Elsa's own authentication is not used (no Elsa login tokens, no signing key).
- The API does **not** check the token's signature (the gateway did), so it must only be reachable through the gateway.
- Optional `UserToken` settings: `Issuer` and `Audience` (checked when set), `RequireExpiration` (default `true`).
- Development only: `POST /api/v1/auth/token` with `{ "name": "<email>", "password": "..." }` returns a token of the same
  shape (unsigned) for the samples and Swagger; it answers 404 elsewhere.
- A user created before emails became logins gets 401 until re-saved once with `emp_id` and `email`.

A user's login (the Elsa user name) is their email; `il_workflow.users` keeps their emp_id, display name, email, optional
mobile_no (digits, optional leading `+`, 7-15) and role. User search matches name, email, emp_id or mobile_no.
Pickers read `POST /api/v1/users/get` (`{role}`) and `POST /api/v1/groups/get` (configurators; supervisors may also list users).

## Groups and users

Every read is a POST with a JSON body (company convention): `.../get` with the filters in the body; list reads
accept an empty body. No endpoint uses GET, a query string or an id in the URL: every value travels in the body.

**Paging** is the same on every paged list (tasks, task events, instance search, users, groups): the request takes
`page_no` (from 1, default 1) and `page_size` (1-100, default 50); the response is `{items, page_no, page_size, total_count}`.
Out of range is a 400. Roles, history and dashboard counts are short and return everything.

Configurations name **member groups**, never single users. A group is a named set of Elsa users with a server-generated id.

| Request | What it does |
| --- | --- |
| `POST /api/v1/groups` | No `id`: create. With `id`: edit `name`/`description` and `add_users`/`remove_users`. `"deleted": true`: soft delete; 400 while a workflow still uses the group (its latest published version, or one with open or draft tickets). |
| `POST /api/v1/groups/get` | `{id}`: one group; `{search}`: names containing it; paged; each with its users. |
| `POST /api/v1/users` | No `id`: create (`emp_id`, `name`, `email`: the login, stored lowercase, `password`, `role`: exactly one role id, optional `mobile_no`, optional `groups`: add the new user to these groups in the same call). With `id`: edit (`emp_id` never changes; a new `email` changes the login; `groups` is refused: use `POST /api/v1/groups`). `"deleted": true`: delete (and leave every group). |
| `POST /api/v1/users/get` | `{id, role, search, include_groups}`, all optional; paged, by name. Never returns passwords. |
| `POST /api/v1/roles` | No `id`: create (`name`, `permissions` such as `user-tasks:claim`). With `id`: edit (the full new permission list). `"deleted": true` with the `id`: delete for good; 400 while a user has the role. |
| `POST /api/v1/roles/get` | `{id}`: one role; empty body: every role. |

Configurators only. Every problem in a save comes back together as one 400 (`messages` lists each one) and nothing is saved:
unknown users, users removed who are not in the group, a name already taken, an unknown id or role. A configurator is an
administrator. See `Groups.http`, `Users.http` and `Roles.http`.

### Roles: what someone may do (one role per user)

A **role** decides *what* a user may do (its Elsa permissions); the workflow's **group lists** decide *where*. The code checks
permissions, never role names, so an edited role behaves predictably. `Authentication.http` creates these three:

| Role | Elsa permissions | In a stage's `groups` | In `monitor_groups` |
|---|---|---|---|
| `Actor` (almost every user) | `workflows/definitions:view/execute`, `workflows/instances:view`, `user-tasks:view/claim/complete` | claim and complete | read the workflow's tickets and tasks; no task actions |
| `Supervisor` | Actor's + `user-tasks:assign/cancel/update` (never `supervise`) | claim and complete (an Actor there) | read + assign, release, cancel, reschedule (never complete) |
| `Configurator` (almost admin) | `*` | everything, in every workflow | everything: the supervisor of every workflow |

## Requests to try, in order

Run one request at a time (VS Code REST Client) and copy the IDs between files.

1. [Authentication.http](Authentication.http): roles, users and login. Sample password `Password123!`.
2. [Workflow-Configuration.http](Workflow-Configuration.http): create, update, validate and publish a configuration.
3. [Ticket-Workflow.http](Ticket-Workflow.http): submit a ticket, approve, reject, correct and resubmit.
4. [Parallel-Approvals.http](Parallel-Approvals.http).
5. [Simple-Assignment.http](Simple-Assignment.http): one small workflow with Bucket, RoundRobin and BestAvailable, one per stage.
5. [Assignment-Policies.http](Assignment-Policies.http): every assignment policy, assignment rules and action rules.
6. [Attribute-Rules.http](Attribute-Rules.http): attributes of every type (from the attribute configuration), rules on them, and the 400s for bad tickets and bad rules.
6. [Fork-Join-Example.http](Fork-Join-Example.http): A, then B/C/D in parallel (wait all), E, then F/G in parallel (wait any), then S.

## The configuration request

`POST /api/v1/workflow-configurations` is the only write endpoint. All `/api/*` JSON names are snake_case.

| Body contains | Result |
|---|---|
| `configuration` only | New definition with a generated `workflow_definition_id`, version 1. |
| `workflow_definition_id` + `configuration` | Creates that definition; once its latest version is published or retired, opens the next version (400 while a draft version exists). |
| `workflow_definition_id` + `workflow_version` + `configuration` | Updates that draft (404 unknown version, 400 if already published). |

`attr_config_version_id`, next to `workflow_definition_id`, pairs an attribute configuration version of the same definition.
`POST /api/v1/workflow-configurations/update-state` (same body) moves a version one step on: Draft → Published → Retired. Retired is final (400): save a new version instead.
`POST /api/v1/workflow-configurations/unpublish` (`{workflow_definition_id, workflow_version}`) retires the published version for good, only while no
instance runs on it and no newer version exists (else 400).

```json
{
  "workflow_definition_id": "expense-claim",
  "configuration": {
    "start_stage": "A",
    "monitor_groups": ["<groupId>"],
    "requester_groups": ["<groupId>"],
    "stages": [
      {
        "stage_key": "A",
        "stage_title": "Initial review",
        "assignment": { "policy": "Bucket", "groups": ["<groupId>"] },
        "actions": [
          { "action_key": "APPROVE", "action_label": "Approve", "kind": "Stage", "stage_keys": ["B"] },
          { "action_key": "REJECT", "action_label": "Reject", "kind": "Correction", "stage_keys": ["A"], "require_reason": true }
        ]
      },
      {
        "stage_key": "B",
        "stage_title": "Final approval",
        "assignment": { "policy": "Specific", "groups": ["<groupId>"] },
        "actions": [
          { "action_key": "APPROVE", "kind": "End" },
          { "action_key": "REFER_UW", "action_label": "Refer to UW", "kind": "Stage", "stage_keys": ["A"], "require_reason": true },
          { "action_key": "REJECT", "kind": "End", "require_reason": true }
        ]
      }
    ]
  }
}
```

Read a version with `POST /api/v1/workflow-configurations/get` and `{ "workflow_definition_id": "...", "workflow_version": 2 }`
(omit the version for the latest). Validate and publish: `POST /api/v1/workflow-configurations/validate` and `.../publish`, body
`{workflow_definition_id, workflow_version}`.
Published versions never change; running tickets keep the version they started with.

### Fields

- **Stages**: `stage_key` (letters, digits, `_`), `stage_title` (the task title) and an optional `stage_description`
  (the task summary).
- **`actions`**: the buttons of a stage. `action_key` is UPPER_CASE (`RESUBMIT` is reserved), `action_label` defaults to the key,
  `require_reason: true` makes `data.reason` mandatory.
- **`kind` + `stage_keys`** on an action: where the ticket goes when the button is pressed.
  - `Stage` + one stage key: open that stage. Two or more stage keys open those stages **in parallel** (see below).
  - `Correction` + one stage key: send the ticket back to the requester; after RESUBMIT it continues at that stage.
  - `End`, no stage keys: finish the ticket (the other open parallel tasks are cancelled).
- **`actions[].rules`** (optional): `{ "conditions": [...], "kind": ..., "stage_keys": [...] }`. When the button is pressed, the first
  rule whose conditions match the ticket attributes decides the route; otherwise the action's own `kind`/`stage_keys` apply.
- **`attr_config_version_id`** (required, next to `workflow_definition_id`): the attribute configuration version this workflow
  uses. Its `applicable_in_workflow` attributes become the workflow's `attributes` on save (`attributes` in the request is ignored, so the `configuration` of a get can be sent back as it is):
  `[{ "key": "claimAmount", "type": "Number", "required": true }]`, typed by `data_type` (Decimal and other numbers `Number`,
  `Date`, `Boolean`, anything else `String`) and required when `is_mandatory`. A ticket, and a resubmitted correction, sends
  these to Elsa, each of its type with every required one present (otherwise 400). Stored with the version, so a running
  ticket keeps the rules it started with. (Setups saved earlier with the retired type `Choice` read it as `String`.)
- **Conditions**: `{ "attribute": "claimAmount", "operator": "GreaterThan", "value": 5000, "or_group": 1 }`. Conditions without an
  `or_group` (or 0) must all match; conditions sharing an `or_group` of 1 or more match when any one of them does.
  Operators: `Equals`, `NotEquals`, `GreaterThan`, `GreaterThanOrEqual`, `LessThan`, `LessThanOrEqual`. A condition must name a
  declared attribute and use a value of its type; the ordered operators need a `Number` or `Date` attribute (checked on save).
  A ticket without that attribute never matches.
- **`assignment.groups`**: the member groups whose members review the stage. Elsa checks membership live, so a change to a
  group applies to open tasks too.
- **`assignment.policy`**:
  - **Pool:** `Bucket`: every member of the groups sees the task and one claims it; only the claimer completes it.
  - `Specific`: with `assignment.rules` (`[{ "conditions": [...], "assign_to": "<user id>" }]`) the first matching rule
    assigns the task directly to that user, who must be a member of the stage groups and have the `Approver` role
    (both checked on save); if they release it, the stage groups can claim it. When no rule matches (or that user has since left
    the groups), the stage groups share the task. Rules are only allowed with `Specific`.
  - **Individual** (assigned to one person; while assigned only they see it, and if they release it the groups can claim it):
    - `RoundRobin`: the members of all the stage groups together, in user-id order, take turns. The turn is the number of
      review tasks Elsa has already created for that workflow and stage (no storage of our own). Two tickets reaching the
      stage at the same instant can go to the same person.
    - `BestAvailable`: the member with the fewest open tasks right now, across all workflows; ties go to the lowest user id.
    - Both only pick members whose role grants `user-tasks:claim` and `complete` (reviewers); with nobody left the task waits for a supervisor.
- **`join`**: set on the stage where parallel branches meet. `"All"` opens it after every branch approved, `"Any"` after the first one
  (the other branch tasks are cancelled).
- **`monitor_groups`** (workflow): members whose role may view tasks read every instance and task of the workflow, count everyone's
  running and completed instances on the dashboard and list its tasks with `scope: All`. That is all monitoring gives: `allowed_actions` stays
  empty (no claim: that needs a stage group) unless the role may also assign, release or cancel (Supervisor). Nobody completes
  through this list.
- **`requester_groups`** (workflow, optional): when given, only members (and configurators) may raise instances of this
  workflow; omitted, anyone whose role may submit. See `Monitors.http`.
- **Instance lists:** `POST /api/v1/workflow-instances/search` (filters on searchable attributes; monitors see the workflows
  they monitor, configurators everything); a single instance's tasks: the task list with `instance_number`.
- **Enums** (`policy`, `kind`, `join`, `operator`) take names, not numbers (Swagger lists the allowed names). A wrong value
  returns 400 in the Result envelope with the field's path, for example `configuration.stages[0].assignment.policy has an invalid value.`
  Every 400 (also a missing required field or a body that is not JSON) uses that envelope, with code `validation_failed`.

### Parallel stages

A route with several stage keys is a fork: `{ "action_key": "SEND", "kind": "Stage", "stage_keys": ["L", "F"] }`.
The target stages (branches) open together. Each branch is a single stage whose buttons go either to the one shared join stage
or to `End` (for example a REJECT that ends the ticket at once). The join stage must set `"join": "All"` or `"join": "Any"`.
Branches and the join stage can only be entered through their fork. See `Parallel-Approvals.http` for a full example.

Every list in a configuration holds group ids (from `POST /api/v1/groups`); the only user id is a rule's `assign_to`.

## Responses

`/api/*` endpoints return `{ "trace_id", "status_code", "messages", "data" }`; errors put a `code` (and `errors[]` for validation) in `data`.
Task commands return 202 (accepted; the next task may take a moment to appear)
or 400 (the task changed: reload and retry). Invalid task data returns Elsa's 422.

## Verify

`dotnet test ILWorkFlow.UnitTests` runs the fast tests (validators, rules, assignment, ticket record, task snapshot, builder).
`dotnet test ILWorkFlow.Tests` runs every sample `.http` file end to end against the running API: it fills the user and group IDs from
the `configured-*` users and groups of Authentication.http and gives every `...DefinitionId` a fresh value, and `# @expect <status>`
(for example 400 or 403) marks a request that must fail that way. Run Authentication.http once first; the API must run in
Development, because the samples log in through `POST /api/v1/auth/token`.

## Not included yet

All-approver/quorum policies, notifications, SLA escalation, attachments and external identity providers.
