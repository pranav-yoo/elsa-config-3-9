# Developer guide: configurable Elsa ticket approvals

## Read this first

We own **configuration**. Elsa owns **execution**. A configuration service is not a second task engine, and the request middleware is not another ticket controller.

The implementation is one ASP.NET Core application. There are no microservices, generic repository layers or domain-wide event buses. Configuration generates a native Elsa flowchart; there is no runtime interpreter.

## Request flow

```text
Configurator token
  -> WorkflowConfigurationController
  -> WorkflowConfigurationService
  -> FluentValidation + application EF configuration snapshot
  -> native Elsa draft / publish services

Requester token
  -> POST /api/v1/workflow-instances/save (SUBMIT)
  -> WorkflowInstanceService: authenticate, validate the data, pin version, requester from the token
  -> Elsa's IWorkflowStarter creates an instance
  -> InitializeTicket
  -> generated flowchart
  -> TicketReview -> native UserTask -> bookmark / persisted wait

Approver token
  -> native User Task claim / complete endpoint
  -> native task permissions, owner and revision checks
  -> configured-ticket form provider -> FluentValidation
  -> Elsa accepts completion and resumes its bookmark
  -> TicketReview.OnReviewCompletedAsync completes with the pressed action key (or Resubmit) and records lastDecision
  -> native flowchart connections choose the next node (ParallelReview holds the branches of a fork)
  -> the End node finishes the workflow; the result is lastDecision in the native workflow output
```

## Files and important methods

| File | Entry points | Why this code exists |
|---|---|---|
| ILWorkFlow.API/Controller/WorkflowConfigurationController.cs | Save, Get, Validate, Publish | Conventional controller; HTTP binding, authorization and responses only. POST implements create/update. |
| ILWorkFlow.Infrastructure/Configuration/WorkflowConfigurationService.cs | SaveAsync (create or update draft), PublishAsync, ApplySetup | Coordinate our schema snapshot with native Elsa version lifecycle; never manage task claims. |
| ILWorkFlow.Contracts/WorkflowConfigurations/Model | records, enums and the configuration entity | Define the supported configuration vocabulary; reject unknown enum values rather than accept arbitrary strings or script source. |
| ILWorkFlow.Application/Validator/*/ | WorkflowConfigurationValidator, TaskDecisionValidator, ExecuteRequestValidator | Configuration consistency, approver eligibility and task completion rules using FluentValidation. |
| ILWorkFlow.Infrastructure/Persistence/WorkFlowDbContext.cs, changelog-files/ | model mapping; Liquibase changesets create and alter the tables | Store version-linked JSONB configuration in the shared il_workflow schema. |
| ILWorkFlow.Infrastructure/Workflows/WorkflowDefinitionBuilder.cs | Build | Compile configuration into a native flowchart; native FlowDecision nodes read persisted typed comparison results. |
| ILWorkFlow.Infrastructure/Workflows/Activities/ | InitializeTicket, TicketReview, ParallelReview, TicketState | Thin typed integration activities around native human tasks; own no task table or claim state. |
| ILWorkFlow.Application/Services/AssignmentResolver.cs | ResolveAsync | Select eligible candidates/initial owner from supported policies; Elsa owns the resulting assignment. |
| ILWorkFlow.Infrastructure/Workflows/TicketFormProvider.cs | ResolveAsync, ValidateAndNormalizeAsync | Make validation unavoidable even when a client calls native Elsa complete directly. |
| ILWorkFlow.API/Middleware/WorkflowRequestGuard.cs | InvokeAsync | Protect existing Elsa routes; it is middleware, not an endpoint/controller. |
| ILWorkFlow.Infrastructure/Persistence/UserTasks/ | UserTaskPostgreSqlModel (model handler) and UserTaskNullableJsonRepository (repository decorator) | Correct a verified provider edge case (tags column) without replacing Elsa task operations. |
| ILWorkFlow.Infrastructure/Authorization/WorkflowAccessService.cs | CanReadInstanceAsync | Restrict ticket reads to the requester, task participants, configurators and the workflow's monitor groups. |
| ILWorkFlow.Infrastructure/Authorization/Caller.cs | Caller.From, Can, IsConfigurator | The signed-in user read once from the claims; matches Elsa permission grants, including wildcards. |
| ILWorkFlow.Infrastructure/Authorization/WorkflowAccess.cs | CanSubmit, CanRaise, CanRead, IsMonitor, CanListAll | Who may raise, read and list tickets, from the caller and the workflow setup. |
| ILWorkFlow.Infrastructure/Identity/TaskPermissions.cs | CanReviewTasksAsync | Whether a user's Elsa role grants user-tasks:claim and complete (round robin, rule users). |
| Program.cs | DI and middleware order | Compose native stores and register our small integration pieces. |

## Identifiers are different things

- Application `id`: numeric configuration record ID. Omitted/null/zero creates; positive updates a draft.
- `definitionId`: stable Elsa workflow family ID; use this in native execute URLs.
- `definitionVersionId`: exact native definition version linked to a configuration snapshot.
- `definitionVersion`: native numeric version that a workflow instance's first submit starts.
- `workflowState.id`: the submitted ticket/workflow instance ID.
- Task `id`: one stage visit's human task. Returning to A creates another task, not a reset of the old task.
- `operationId`: one native task command UUID. Reuse the original command body for a retry.
- `expectedRevision`: the native task revision for task commands. Configuration `revision` is a separate, internal counter returned in responses; clients never send it.
- `workflow_definition_id` / `workflow_version`: the configuration family and one of its versions (the Elsa version number, not its row ID). Updates need both; omitting the version creates a new version.

## Configuration and publishing

`SaveAsync` runs asynchronous FluentValidation, creates or loads a native draft, generates its graph and persists the application snapshot. A unique version index and EF concurrency token supplement validation.

`PublishAsync` takes a PostgreSQL advisory transaction lock per workflow family. This serializes saves, new versions and publishes across application processes. It does not serialize unrelated workflows.

Elsa uses separate EF contexts, so this is **not** a single transaction spanning every native write. We therefore commit `Ready=true` only after native publication succeeds. A workflow instance's submit refuses a version without a ready, frozen matching configuration and generated-definition hash. A partial failure can leave native work to retry/reconcile; it cannot admit incomplete configuration through a workflow instance submit. An initial-save failure may leave an orphan native draft that an administrator can inspect/delete.

Elsa normalizes serialized drafts. Hash the representation read back from its native store, not the pre-save JSON text. The hash is an integrity check against accidental raw edits, not an authorization secret. Trusted administrators/SDK callers must still follow the configuration boundary.

`Frozen` remains true after a newer version retracts this version. Old instances may still reference it. Saving a definition ID without a version uses Elsa's draft creation from the published version and builds the new draft from the configuration in the request, so a new version never depends on an older snapshot.

## Why a generated graph plus a typed review activity?

The graph's connections are the executable routes. The review wrapper does not calculate a destination. It completes with an outcome named after the pressed action key (for example `APPROVE` or `REFER_UW`), and Elsa follows the connection with that port name. There are no decision nodes and no JavaScript expressions in the generated graph.

Custom action labels represented as nested `Input<string>` inside literal JSON failed conversion in Elsa 3.9 during the research (3.10 reads plain-string labels, but expression labels are still code-first only). `TicketReview` constructs `UserTaskActionDefinition` in typed C# with uppercase keys and readable labels. The completion callback maps the key the client sent (any casing) back to the configured key before using it as the outcome.

## Attributes, revisions and correction

`attributes` is the ticket's business data, checked against the version's declared `attributes`; rules route and assign on it. `TicketState` (the ticket record, the only module that knows the output keys) saves it as revision 1 in workflow output (`attributes`, `attributeRevision`, `attributeHistory`). Completed activity contexts can be pruned, so final outcome/history must not live only in `ActivityExecutionContext.Properties`.

Pending review tasks carry a `TaskSnapshot` (their stage, kind, assignment and names), which is also their form binding. Form validation must use that binding, not the latest editable database configuration. Review accepts string `reason`/`comment` only; attributes are frozen. An action with `require_reason` needs a nonblank reason. Elsa itself rejects action keys the task does not offer (422 `invalid-action`).

Correction creates an assigned task for the original requester. Resubmit supplies a new `attributes` object, appends a revision and completes with the `Resubmit` outcome. The graph fixes the return stage using the correction destination's `stageKey`. D -> correction -> D intentionally does not rerun earlier stages.

## Middleware and access control

Middleware runs after authentication/authorization and before native Elsa handlers. The configuration controller does not own native execute URLs; therefore endpoint validation alone would be bypassable if placed only there.

`SwaggerPreview=true` is Development-only documentation mode. Elsa's migrations are skipped. The guard returns 503 for every write; login remains available for browsing authorized endpoints.

`WorkflowInstanceService.SaveAsync` validates before an Elsa instance is created, takes the requester from the token, and starts the pinned published version with no other inputs. Elsa's own REST API (dispatch, import, administration) is not mapped unless `ElsaApi:Enabled`. Start is synchronous; no HTTP identity is read from a later background workflow callback.

Native `workflows/instances:view` is broader than ticket ownership. Individual instance/journal reads have an additional requester/participant check. Participation is queried through Elsa's scoped task repository, not by fetching all work and filtering after pagination. Broad instance listing/export/administration remains supervisor-only. API IDs do not themselves grant access.

Request and action keys use the documented casing. Keep `ElsaApi:Enabled` off in production: Elsa's endpoints carry none of the ticket rules. Configuration/directory tenancy is limited to the default organization in this version.

Native User Tasks still enforce candidate claim rights, current owner completion, manager permissions, task revisions and operation idempotency. Do not replace these with application booleans or state columns.

## Identity EF versus User Tasks EF

Elsa Identity EF persists local users, password hashes, roles and permissions. Native user creation returns a generated ID. Username and email are not interchangeable with that ID.

User Tasks EF persists tasks and references to participant IDs. It does not create login accounts. Approvers, requesters and supervisors are all local Elsa Identity users; configurations name member groups of them (`ilworkflow.member_groups`, managed through `/api/v1/groups`).

## PostgreSQL compatibility fixes

Checked against Elsa 3.10.3 (upgraded from 3.9.0):

1. **Tags column (still needed).** The native migration creates `UserTasks.TagsJson` as text, while Npgsql infers an array for the primitive collection, so starting a ticket fails with "Reading as List<string> is not supported for fields having DataTypeName 'text'". An Elsa model-creation handler (`UserTaskPostgreSqlModel`) applies a text-JSON conversion and change comparer. Legacy empty-array text `{}` is read as an empty list. No native table rewrite or replacement task table is introduced.
2. **Nullable JSON reads (fixed in 3.10, workaround removed).** 3.9 returned a nullable `JsonElement` containing Undefined for a database JSON null, which broke REST serialization. 3.10 reads `JsonElement?`, so the `UserTaskNullableJsonRepository` decorator was deleted.

The native keyword-search predicate includes `Tags.Any`, which is not translatable through the text converter. The middleware returns explanatory HTTP 400 for keyword `search` rather than a provider HTTP 500. Scope, status, instance, reference and other supported filters remain native.

Other 3.10 checks: `UserTasksFeature` now registers its own activities (our extra `AddActivitiesFrom<UserTask>()` was removed). The default notification sink and workflow resumer are still singletons, so they stay re-registered as scoped. `SiblingTaskFinalizer` is still needed: without it, tasks cancelled by a fork/join stay `Assigned` until the reconciliation worker runs.

Upgrading: Elsa applies its own EF migrations at startup (3.10 adds `WorkflowDefinitionRegistryGeneration` and `TenantScopedDefinitionIds`), so keep a database backup before upgrading; going back to 3.9 afterwards is not supported. A ticket created on 3.9.0 was resumed and completed on 3.10.3 during the upgrade check. Re-test these three items on every Elsa upgrade.

## Verification and remaining boundaries

`ILWorkFlow.Tests/ConfigurationVersionTests.cs` exercises the configuration endpoints against a running API: create, update, get by version, validate, publish, immutability and permissions.

`ILWorkFlow.Tests/HttpFileSequenceTests.cs` runs every sample `.http` file exactly as written (one test case per file), filling `PASTE_*` user and group IDs from the `configured-*` users and groups and giving each `...DefinitionId` a fresh value. A request marked `# @expect 400` (or 409) must fail that way; optional alternatives stay commented out.

Pending-task restart recovery must be tested after changes to activity types, callback method names, serialization, storage drivers or provider configuration. Keep legacy registered activity types while persisted instances can reference them.

The native task command store can race after its initial operation lookup. PostgreSQL uniqueness errors are mapped to HTTP 409 at the API boundary; the database constraint remains authoritative. Concurrent-claim tests use distinct operation IDs and require one winner, with an explicit denial/conflict for the other caller.

Native completion is asynchronous: 202 is acceptance, not proof the next task exists yet. Poll the next task/instance. Submission retries are not yet deduplicated; correlation IDs are searchable references, not idempotency keys. An outbox/idempotent submission mechanism, parallel approval thresholds, large payload/retention policies, multi-node runtime coordination, production identity-directory linking, attachments and notifications are later work.

## Named definitions

Pass workflow_definition_id in the configuration POST to set the native Elsa family ID. The attribute catalog and conditional routing were removed; migration 202611260001_DropWorkflowAttributes drops the old table.
