# Guided tour of the codebase

A walk through the code in the order that makes it easiest to learn. Read it top to bottom once; later, jump to the feature
you are changing. Words like *ticket*, *stage* or *monitor* are defined in `GLOSSARY.md`.

---

## 1. The big picture

This API runs **approval workflows**. A configurator describes a workflow in JSON (stages, who reviews each stage, which
buttons each stage has). A requester raises a **ticket** (a workflow instance) with some data. Approvers get **tasks**,
press buttons, and the ticket moves from stage to stage until it ends.

We do not run the workflow ourselves. **Elsa** (a .NET workflow engine, version 3.10.3) does: it saves the running
workflow, creates the tasks, and wakes up again when a task is completed. Our code does three things around Elsa:

1. Turns the configurator's JSON into an Elsa workflow (a flowchart) and publishes it.
2. Keeps our own data in the `il_workflow` tables: configurations, tickets and their data, the audit, users, groups.
3. Offers one clean API (`/api/v1/...`) with our rules on top of Elsa's (who may see or do what).

## 2. The four projects (layers)

```
ILWorkFlow.API            HTTP only: controllers, error handling, JSON settings, Swagger
      ↓ calls
ILWorkFlow.Application    The rules of each feature: services and validators
      ↓ calls
ILWorkFlow.Infrastructure Database (EF Core), Elsa, identity, Kafka; one "Infra" class per area
      ↓ all use
ILWorkFlow.Contracts      The request/response shapes and enums (no logic)
```

Every request follows the same path. Learn it once and every feature reads the same way:

```
Controller  →  Service (Application)  →  Infra (Infrastructure)  →  PostgreSQL / Elsa
                 ↑ validators check the request here first
```

- Controllers are thin: one line each, `ApiResultHelper.Ok(await service.SomethingAsync(User, request, ct))`.
- Services hold the business rules and throw a `DomainException` (`Errors.Validation(...)`, `ErrorCode.Forbidden`...) when
  something is not allowed.
- Infra classes are the only ones that touch the database or Elsa. Each has an interface in `Infrastructure/Interface/`.
- Every response has the same envelope: `{ trace_id, status_code, messages, data }` (`Contracts/SharedContracts/Result.cs`).
  Errors use it too: `API/Middleware/ExceptionHandlingMiddleware.cs` turns every exception into it, and
  `ApiResultHelper.InvalidRequest` does the same for requests that are not valid JSON.

## 3. Reading order

| Day | Read | Why |
|---|---|---|
| 1 | `API/Program.cs`, `Infrastructure/DependencyInjection.cs`, `Application/DependencyInjection.cs` | What starts and what is registered |
| 1 | `Infrastructure/Authorization/Caller.cs` | How every service knows who is calling |
| 1 | `API/Controller/UsersController.cs` → `Application/Services/UserService.cs` → `Infrastructure/Services/UserInfra.cs` | The simplest full feature: learn the path here |
| 2 | `Contracts/WorkflowConfigurations/Model/WorkflowSetup.cs`, `StageAction.cs`, `AssignmentDefinition.cs` | The shape of a workflow |
| 2 | `Application/Services/WorkflowConfigurationService.cs` | Save, validate, publish a workflow |
| 3 | `Application/Services/WorkflowInstanceService.cs` | Raise, submit, act, cancel: the heart of the app |
| 3 | `Infrastructure/Workflows/Activities/TicketReview.cs` | How one stage becomes one Elsa task |
| 4 | `Application/Services/TaskService.cs` → `Infrastructure/Services/TaskInfra.cs` | Task list, filters, sorting, dashboard count |
| 4 | `Infrastructure/Authorization/WorkflowAccess.cs`, `TaskAccessPolicy.cs` | Who may see and do what |

Then run the samples: each `.http` file in the repository root is a working story you can follow request by request
(`Ticket-Workflow.http` first).

---

## 4. Feature by feature

### 4.1 Startup
- `API/Program.cs`: reads settings (appsettings, user secrets), refuses to start with unsafe secrets, registers the three
  layers, then the middleware: errors → routing → authentication → `WorkflowRequestGuard` (only the default organization)
  → authorization → controllers.
- `Infrastructure/DependencyInjection.cs`: switches on Elsa's modules (identity, workflow storage, user tasks), our
  `WorkFlowDbContext`, every Infra class, and the Kafka audit.
- Our tables are **not** created by the app: run `changelog-files/*.sql` (Liquibase) in number order.

### 4.2 Who is calling
The company gateway checks every token before it reaches this API. This API only asks: **which user is it?**
```
token → email claim → Elsa user whose name is that email → that user's id, role, permissions, groups
```
- `Authentication/UserTokenAuthentication.cs` is the only authentication (Elsa's own is switched off). It reads the claim
  named `EmailClaim` (`"email"`; change that one constant if the company token names it differently), lowercases it, and
  finds the Elsa user with that name. No such user: 401. Every other claim in the token (roles, "admin") is ignored.
- It then builds the request's claims from that user: id, role, permissions, and (`Groups/GroupClaims.cs`) member groups.
- `Authorization/Caller.cs` reads those claims back: `Caller.From(User)` gives `Id`, `Tenant`, `Groups`, and helpers like
  `Can("user-tasks", "claim")` and `IsConfigurator`. Every service starts with it.
- The signature is **not** checked here (the gateway did), so the API must only be reachable through the gateway.
- Development only: `POST /api/v1/auth/token` (`AuthController` → `Authentication/UserTokenIssuer.cs`) checks a user's
  email and password and returns a token of the same shape, so the samples and tests can log in without the gateway.

### 4.3 Users, roles, groups
- **Roles** are Elsa's (`RoleService` → `RoleInfra`): a name and permissions such as `user-tasks:claim`.
- **Users**: the login lives in Elsa (user name = email, password, one role); our details (emp_id, name, email, mobile)
  live in `il_workflow.users` (`UserService` → `UserInfra`, entity `UserRecord`).
- **Member groups** are ours (`GroupService` → `GroupInfra`, tables `member_groups` and `member_group_users`). Workflows
  name groups, never single users. `Groups/MemberGroups.cs` answers "who is in which group" for the rest of the code.

### 4.4 Configure and publish a workflow
Request: `POST /api/v1/workflow-configurations` with `workflow_definition_id`, `attr_config_version_id` and `configuration`.

1. `WorkflowConfigurationService.SaveAsync` loads the attribute configuration version (the office's table) and derives
   the workflow's attributes: every attribute with `applicable_in_workflow: true` (`InstanceData.WorkflowAttributes`).
2. `Validator/WorkflowConfigurations/WorkflowConfigurationValidator.cs` checks the whole setup: stages exist, buttons
   route to real stages, groups exist, rules use real attributes, parallel stages are shaped correctly.
3. `Infrastructure/Workflows/WorkflowDefinitionBuilder.cs` turns the setup into Elsa flowchart JSON.
4. `Services/WorkflowConfigurationVersionInfra.cs` saves it as an Elsa draft and keeps our row in `workflow_configurations`
   (one per Elsa version). `.../publish` publishes it through Elsa; a published version never changes.

### 4.5 Raise and submit a ticket
Request: `POST /api/v1/workflow-instances/save` with `save_type` DRAFT or SUBMIT and the `data` (sections of attributes).

`WorkflowInstanceService.SaveAsync`, step by step:
1. New ticket: finds the published version, checks the caller may raise it (`WorkflowAccess.CanRaise`: requester groups),
   creates the row with a number like `2612000001` (`Rules/InstanceNumber.cs`).
2. Checks the data against the attribute configuration (`InstanceValidators.cs`, `Rules/InstanceData.cs`).
3. DRAFT: saves `draft_data` and stops.
4. SUBMIT: saves `current_data`, writes the audit row and the search rows (section 4.10), commits.
5. Starts the Elsa workflow (first submit) or completes the correction task (a resubmit).

Inside Elsa the flowchart then runs our activities:
- `Activities/InitializeTicket.cs` records the requester and data in the workflow output (`Activities/TicketState.cs`).
- `Activities/TicketReview.cs` opens one stage: `Rules/AssignmentResolver.cs` decides who gets the task (Bucket: the
  groups share it; Specific: one user by rule; RoundRobin; BestAvailable), `TaskSnapshot.cs` stores what the task needs,
  and Elsa creates the user task and **waits** (the workflow is saved to the database until someone acts).

### 4.6 Approve (or press any button)
1. The approver lists tasks: `POST /api/v1/instance-management/tasks` (section 4.8).
2. Claims one: `.../tasks/claim` (`TaskService` → `TaskInfra` → Elsa's task manager).
3. Presses a button: `POST /api/v1/instance-management/actions` → `WorkflowInstanceService.ActAsync`: checks they hold
   the task, validates the button (`InstanceActionRequestValidator`), writes the audit row, then completes the Elsa task.
4. Elsa calls `Workflows/TicketFormProvider.cs` (which runs `Rules/TaskDecisionValidator.cs`) so a button can never be
   pressed without our rules, then follows the button's route (or the first matching rule: `Rules/RuleEvaluator.cs`) to
   the next stage, back to the requester (correction), or to the end.

### 4.7 Correction
A button with `kind: Correction` sends the ticket back to the requester. They get a task of type
`configured-ticket:correction`, fix the data and submit again (`SaveAsync` sees the held correction task and completes it
with `RESUBMIT`). Details: `docs/stages/05-correction.md`.

### 4.8 Task list, filters, sorting, dashboard count
- `TaskService.ListAsync`: one row per ticket from our table, with its current task (`Rules/CurrentTask.cs`); scope `Available` (a task I could claim), `Pending` (a task I hold), `Running` and `Completed` (open and finished instances I took part in), `All` (all of these together, cancelled ones too). Filters on attributes and the created date are answered from our tables
  (`WorkflowInstanceInfra.ListAsync`), as are sorting and paging; Elsa only says which tickets have a task I hold or may claim (`TaskInfra.InstanceIdsAsync`).
- `TaskInfra.ViewAsync` says what `Available` and `Pending` mean (always one's own), `WorkflowInstanceInfra.Seen` what `Running` and `Completed`
  mean (one's own, plus everyone's in monitored workflows, without those waiting for the caller); the dashboard count uses the same
  methods, so a number and its list always agree.
- `TaskService.CountAsync`: one row per workflow, all four counting tickets.
- `TaskService.FiltersAsync` (`.../task-filters`): what the list can filter and sort on.

### 4.9 Read, history, cancel
- `workflow-instances/get`: the ticket, brought up to date with Elsa first (`WorkflowInstanceInfra.FollowElsaAsync`).
- `workflow-instances/history`: the audit rows (`stage_submissions`), oldest first, with names.
- `instance-management/cancel`: stops the Elsa run and closes its tasks (`SiblingTaskFinalizer`), marks it CANCELLED.

### 4.10 The audit (and Kafka)
Every submit, button and cancel writes one **audit row** (`stage_submissions`); a submit also rewrites the ticket's
**search rows** (`instance_search_index`, one row per searchable attribute, used by filters and sorting).
- `Kafka:Enabled` false (default): `AuditInfra.AddAsync` adds them in the same transaction as the step.
- `Kafka:Enabled` true: the step publishes one message (`AuditMessage`) after Elsa answers; `Services/AuditConsumer.cs`
  stores it. If Kafka cannot be reached, the API stores it itself. Delete `AuditConsumer.cs` if the office consumes the topic.

### 4.11 Who may see and do what
| Rule | Where |
|---|---|
| May raise a workflow (role may execute; requester groups when set) | `WorkflowAccess.CanRaise` |
| May read a ticket (configurator, requester, monitor, or anyone who had one of its tasks) | `WorkflowAccess.CanRead`, `WorkflowAccessService` |
| May act on a task (Elsa's rules, plus monitors by their role: view, assign, cancel; never complete) | `TaskAccessPolicy` |
| Sees everyone's tickets (`scope All`, Running, Completed) | `TaskInfra.EveryonesDefinitionsAsync` |

A task's `allowed_actions` is computed from the same rules, so the UI never shows a button the API would refuse.

---

## 5. The five hard parts (read these slowly)

1. **Rules** (`Rules/RuleEvaluator.cs`, `Contracts/.../Condition.cs`): a button or an assignment can depend on the data,
   for example "claimAmount ≥ 10000 → CFO stage". Conditions without `or_group` must all match; conditions sharing an
   `or_group` match when any one does. The validator makes sure every rule names a real attribute with a value of its type.
2. **Parallel stages** (`Activities/ParallelReview.cs`, `Rules/ForkTopology.cs`, `SiblingTaskFinalizer.cs`): a button with
   two or more stage keys opens those stages at the same time; the stage they all lead to (the join) waits for All or Any.
   When the fork finishes, the other open branch tasks must be closed: that is what `SiblingTaskFinalizer` does.
3. **Assignment policies** (`Rules/AssignmentResolver.cs`, `Authorization/AssignmentLoad.cs`): RoundRobin takes turns,
   BestAvailable counts each member's open tasks and picks the least busy.
4. **`ElsaTaskQuery`** (`Persistence/UserTasks/ElsaTaskQuery.cs`): Elsa's public task query cannot filter by our data, so
   this class calls Elsa's own **private** query methods (found by reflection) and adds our filters. It is the most
   fragile file: if Elsa is upgraded, `EnsureBound` fails at startup and tells you to update it.
5. **Kafka audit** (`Services/AuditInfra.cs`, `AuditConsumer.cs`): two ways to write the same rows (in the step, or later
   from a message), with a fallback and duplicate protection (`row_version`).

## 6. Where the data lives

| Table (`il_workflow`) | Holds | Written by |
|---|---|---|
| `workflow_configurations` | one row per Elsa workflow version: the setup JSON, published or not | `WorkflowConfigurationVersionInfra` |
| `attribute_configuration` | the office's attribute definitions (sections, data types, flags) | the office API (locally: `dev/attribute-configurations`) |
| `workflow_instances` | one row per ticket: number, status, current stage, data | `WorkflowInstanceInfra` |
| `stage_submissions` | the audit: one row per submit, button, cancel | `AuditInfra` |
| `instance_search_index` | searchable attribute values per ticket, typed | `AuditInfra` → `WorkflowInstanceInfra.ReplaceSearchRowsAsync` |
| `instance_number_counters` | the monthly ticket counter | `WorkflowInstanceInfra.NextNumberAsync` |
| `dashboard_layouts` | the order of dashboard columns | `DashboardLayoutInfra` |
| `member_groups`, `member_group_users` | groups and their members | `GroupInfra` |
| `users` | employee details next to the Elsa login | `UserInfra` |

Elsa keeps its own tables (workflow definitions and instances, user tasks, identity); we reach them only through Elsa's
services, except `ElsaTaskQuery` (hard part 4).

## 7. Changing something safely

- **A new request field**: add it to the record in `Contracts`, read it in the service, add a line to a `.http` sample
  that checks it.
- **A new column**: append a new changeset to its file in `changelog-files/` (never edit one that has already run), add
  the property to the entity and its column name in `WorkFlowDbContext.OnModelCreating`.
- **The company token names the email claim differently**: change `UserTokenAuthentication.EmailClaim`; nothing else.
- **A new rule or check**: put it in the feature's validator (`Application/Validator/...`) so the error comes back as a 400
  with the field name.
- **Then verify** (see `CLAUDE.md`): `dotnet build ILWorkFlow.slnx --no-incremental`, `dotnet test ILWorkFlow.UnitTests`,
  and with the API running, `dotnet test ILWorkFlow.Tests` (runs every `.http` sample).

More detail per stage: `docs/stages/README.md`. This tour: `docs/GUIDED-TOUR.md`. Terms: `GLOSSARY.md`. Moving into the office codebase: `MIGRATION.md`.
