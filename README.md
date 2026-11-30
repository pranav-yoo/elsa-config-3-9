# Configurable ticket approvals with Elsa 3.10

An approval workflow API. A configurator describes the stages of a workflow in JSON; the API turns that JSON
into a normal **Elsa 3.10** flowchart. Elsa then runs the tickets, stores them in PostgreSQL and creates the
user tasks (inbox items with buttons such as Approve / Reject).

## Projects

| Project | What it contains |
|---|---|
| ilworkflow.Contracts | The public shape of the API: request/response records plus the workflow model inside them (`WorkflowSetup`, `StageDefinition`, `StageAction`, ...). No dependencies. |
| ilworkflow.Core | The business rules, one folder per feature: validators, `AssignmentResolver`, service interfaces. No Elsa, EF Core or ASP.NET. |
| ilworkflow.Infrastructure | Everything Elsa and PostgreSQL: flowchart builder, custom activities, task service, EF Core, identity. |
| ilworkflow.API | `Program.cs`, controllers, middleware, settings. |
| ilworkflow.UnitTests | Fast tests (no server, no database): `dotnet test ilworkflow.UnitTests`. |
| ilworkflow.Tests | Live API tests (need a running API and PostgreSQL; currently outdated, see Verify). |

### Where things live

```
ilworkflow.Contracts/
  WorkflowConfigurations/   Model/ (WorkflowSetup, StageDefinition, StageAction, ...), Requests/, Responses/
  Tasks/Requests/
  Common/                   Result<T>
ilworkflow.Core/
  WorkflowConfigurations/   Validators/, WorkflowConfiguration (database row), IWorkflowConfigurationService
  Tasks/                    Validators/ (TaskDecisionValidator), AssignmentResolver, IApproverDirectory
  Tickets/                  Validators/ (ExecuteRequestValidator)
  Common/                   ApiException, ConfigurationJson
  DependencyInjection.cs    AddCore()
ilworkflow.Infrastructure/
  Workflows/                WorkflowDefinitionBuilder (setup -> Elsa flowchart), Activities/, TicketFormProvider, SiblingTaskFinalizer
  Configuration/            WorkflowConfigurationService (save / validate / publish)
  Persistence/              ApplicationDbContext (incl. table mapping), Migrations/, UserTasks/ (PostgreSQL fixes)
  Authentication/ Authorization/ Identity/
  DependencyInjection.cs    AddInfrastructure(): Elsa engine, database, task services, identity
ilworkflow.API/
  Controllers/ Middleware/ Extensions/ (AddApi)
```

Dependencies: API → Infrastructure → Core → Contracts (API also references Core and Contracts). Contracts has no dependencies and Core only adds FluentValidation, so its rules are unit-tested without Elsa or a database;
Infrastructure implements Core's interfaces (for example `IApproverDirectory`). Package versions live in `Directory.Packages.props`
(all Elsa packages on 3.10.3); shared project settings in `Directory.Build.props`.
New here? Start with the [stage-by-stage code reference](docs/stages/README.md): it follows one ticket from configuration to the end and names
the class and method behind every step. See also the [architecture notes](docs/ARCHITECTURE.md) and the [developer guide](docs/DEVELOPER-GUIDE.md).

## Start

```powershell
dotnet build ilworkflow.slnx
# First setup only:
pwsh -NoProfile -ExecutionPolicy Bypass -File ./Setup.ps1
dotnet run --project ilworkflow.API --launch-profile http
```

Open http://localhost:5000/swagger. Development uses PostgreSQL on localhost:5432, database `ilworkflow`, user `postgres`.
Put the database password and `Identity:Tokens:SigningKey` (32+ characters) in user secrets (`UserSecretsId` `ilworkflow-elsa-local`).

Documentation only, without PostgreSQL: `dotnet run --project ilworkflow.API --launch-profile http -- --SwaggerPreview true` (business operations return 503).

## How a ticket flows

```
1. Configurator  POST /api/workflow-configurations                   save a draft (validated, compiled to an Elsa flowchart)
2. Configurator  POST /api/workflow-configurations/{id}/versions/{v}/publish
3. Requester     POST /elsa/api/workflow-definitions/{id}/execute    { "input": { "attributes": { ... } } }
4. Approver      GET  /api/tasks?scope=assigned                       the task shows the stage's buttons
5. Approver      POST /api/tasks/{taskId}/complete                    { "action_key": "APPROVE", "data": { "comment": "ok" } }
6. Anyone        GET  /elsa/api/workflow-instances/{instanceId}       status Finished; workflowState.output.lastDecision = the last action pressed
```

`attributes` is the ticket's business data (for example `{ "claimAmount": 6000 }`). It is stored with every revision and
shown on tasks, but the workflow does not interpret it. Elsa's status `Finished` means the ticket ended; `lastDecision`
is the action key that ended it (for example `APPROVE` or `REJECT`).

## Requests to try, in order

Run one request at a time (VS Code REST Client) and copy the IDs between files.

1. [Authentication.http](Authentication.http): roles, users and login. Sample password `Password123!`.
2. [Workflow-Configuration.http](Workflow-Configuration.http): create, update, validate and publish a configuration.
3. [Ticket-Workflow.http](Ticket-Workflow.http): submit a ticket, approve, reject, correct and resubmit.
4. [Parallel-Approvals.http](Parallel-Approvals.http).
5. [Assignment-Policies.http](Assignment-Policies.http): pool, round robin and denied actions.
6. [Fork-Join-Example.http](Fork-Join-Example.http): A, then B/C/D in parallel (wait all), E, then F/G in parallel (wait any), then S.

## The configuration request

`POST /api/workflow-configurations` is the only write endpoint. All `/api/*` JSON names are snake_case.

| Body contains | Result |
|---|---|
| `configuration` only | New definition with a generated `workflow_definition_id`, version 1. |
| `workflow_definition_id` + `configuration` | Creates that definition (409 if it exists). |
| `workflow_definition_id` + `workflow_version` + `configuration` | Updates that draft (404 unknown version, 409 if already published). |

```json
{
  "workflow_definition_id": "expense-claim",
  "configuration": {
    "name": "Expense claim",
    "start_stage": "A",
    "supervisors": ["<userId>"],
    "stages": [
      {
        "key": "A",
        "title": "Initial review",
        "assignment": { "policy": "Bucket", "members": ["<userId>", "<userId>"] },
        "actions": [
          { "key": "APPROVE", "label": "Approve", "destinations": [ { "kind": "Stage", "stage_key": "B" } ] },
          { "key": "REJECT", "label": "Reject", "destinations": [ { "kind": "Correction", "stage_key": "A" } ], "require_reason": true }
        ]
      },
      {
        "key": "B",
        "title": "Final approval",
        "assignment": { "policy": "Specific", "members": ["<userId>"] },
        "actions": [
          { "key": "APPROVE", "destinations": [ { "kind": "End" } ] },
          { "key": "REFER_UW", "label": "Refer to UW", "destinations": [ { "kind": "Stage", "stage_key": "A" } ], "require_reason": true },
          { "key": "REJECT", "destinations": [ { "kind": "End" } ], "require_reason": true }
        ]
      }
    ]
  }
}
```

Read a version with `POST /api/workflow-configurations/get` and `{ "workflow_definition_id": "...", "workflow_version": 2 }`
(omit the version for the latest). Validate and publish: `POST /api/workflow-configurations/{id}/versions/{version}/validate` and `.../publish`.
Published versions never change; running tickets keep the version they started with.

### Fields

- **`actions`**: the buttons of a stage. `key` is UPPER_CASE (`RESUBMIT` is reserved), `label` defaults to the key,
  `require_reason: true` makes `data.reason` mandatory.
- **`destinations`**: where the ticket goes when the button is pressed. Each entry has a `kind`:
  - `Stage` + `stage_key`: open that stage.
  - `Correction` + `stage_key`: send the ticket back to the requester; after RESUBMIT it continues at `stage_key`.
  - `End`: finish the ticket (the other open parallel tasks are cancelled).
  - Two or more `Stage` entries open those stages **in parallel** (see below).
- **`assignment.policy`**, two groups:
  - **Pool:** `Bucket`: all members see the task and one claims it; only the claimer completes it. A single member gets it directly.
  - **Individual** (the task is assigned automatically to one member; while assigned only they see it. If they release it,
    every eligible member of the stage sees it as available and any of them can claim it, as in a pool):
    - `Specific`: exactly one member owns the task.
    - `RoundRobin`: members in list order, one after another, then from the start again, whatever their workload (2+ members).
      The turn is the number of review tasks Elsa has already created for that workflow and stage (no storage of our own),
      so every task, including a ticket coming back after a correction, takes the next turn. Two tickets reaching the stage
      at the same instant can both go to the same member; the order then continues. A member who lost the Approver role is
      skipped and the next member takes that turn.
    - `BestAvailable`: the member with the fewest open tasks right now, across all workflows; finished work does not count (2+ members).
      Ties go to the first member in the list, and two tickets created at the same instant can pick the same member.
- **`actions[].denied_members`**: user IDs who may not press that button, on every route. A pool member denied every action can see the task but never complete it.
- **`join`**: set on the stage where parallel branches meet. `"All"` opens it after every branch approved, `"Any"` after the first one
  (the other branch tasks are cancelled).
- **`supervisors`**: users with role `workflow_supervisor` who can read every instance of this workflow.

### Parallel stages

A button with several destinations is a fork: `{ "key": "SEND", "destinations": [ {"kind":"Stage","stage_key":"L"}, {"kind":"Stage","stage_key":"F"} ] }`.
The target stages (branches) open together. Each branch is a single stage whose buttons go either to the one shared join stage
or to `End` (for example a REJECT that ends the ticket at once). The join stage must set `"join": "All"` or `"join": "Any"`.
Branches and the join stage can only be entered through their fork. See `Parallel-Approvals.http` for a full example.

Members, owners and supervisors are Elsa user IDs (returned when the user is created), not usernames. Members need the `Approver` role.

## Responses

`/api/*` endpoints return `{ "trace_id", "status_code", "messages", "data" }`; errors put a `code` (and `errors[]` for validation) in `data`.
Elsa's own `/elsa/api/*` endpoints keep Elsa's format. Task commands return 202 (accepted; the next task may take a moment to appear)
or 409 (the task changed: reload and retry). Invalid task data returns Elsa's 422.

## Verify

`Tests/smoke_workflow.py` runs the full flow against a live API (configuration, publish, custom action, correction, rejection,
parallel fork with wait all / wait any):

```powershell
python Tests/smoke_workflow.py --attributes
```

`dotnet test ilworkflow.UnitTests` runs 40 fast tests for the validators, `AssignmentResolver` and the flowchart builder.
The C# live tests in `ilworkflow.Tests` still target the removed conditional-routing feature and need updating before use.

## Not included yet

Conditional routing on attribute values, all-approver/quorum policies, notifications, SLA escalation, attachments and external identity providers.
