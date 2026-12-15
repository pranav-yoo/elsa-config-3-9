# Stage-by-stage code reference

These files follow **one ticket through its whole life** and name the exact class and method that runs at each step.
Read them in order the first time; later, jump to the stage you are changing.

| # | Stage | What happens | Main code |
|---|---|---|---|
| 0 | [Startup](00-startup.md) | Settings, service registration, middleware order | `Program.cs`, `*/DependencyInjection.cs` |
| 1 | [Configure](01-configure.md) | Save a workflow setup; it is validated and compiled into an Elsa flowchart | `WorkflowConfigurationService.SaveAsync`, `WorkflowConfigurationValidator`, `WorkflowDefinitionBuilder` |
| 2 | [Publish](02-publish.md) | Freeze a version so tickets can start | `WorkflowConfigurationService.PublishAsync` |
| 3 | [Submit a workflow instance](03-submit-ticket.md) | Requester raises and submits an instance; the data is checked and the exact version started | `WorkflowInstanceService.SaveAsync`, `InitializeTicket` |
| 4 | [Review task](04-review-task.md) | A stage creates a user task, someone presses a button, the ticket moves on | `TicketReview`, `AssignmentResolver`, `InstanceManagementController`, `TicketFormProvider` |
| 5 | [Correction](05-correction.md) | Ticket goes back to the requester, who resubmits | `TicketReview` (correction mode), `TicketState.AddAttributeRevision` |
| 6 | [Parallel fork / join](06-parallel-fork-join.md) | One button opens several stages at once; a join waits for All or Any | `ParallelReview`, `SiblingTaskFinalizer`, `CheckForks` |
| 7 | [Finish and read](07-finish-and-read.md) | Ticket ends; clients read its result and history | `Elsa.End`, `WorkflowAccessService` |
| 8 | [Security and errors](08-security-and-errors.md) | Who may call what, and how errors become HTTP responses | `UserTokenAuthentication`, `Caller`, `WorkflowRequestGuard`, `ExceptionHandlingMiddleware` |
| 9 | [Elsa specifics](09-elsa-specifics.md) | Which Elsa features are used, and the workarounds still needed on 3.10 | `Infrastructure/DependencyInjection.cs`, `Persistence/UserTasks` |

## The whole picture

```
Configurator                         Requester                 Approvers                    Anyone involved
    │                                    │                         │                              │
    │ 1 POST /api/v1/workflow-configurations│                         │                              │
    │   (setup JSON) ──► validate ──► compile to Elsa flowchart ──► Elsa draft                    │
    │ 2 POST .../publish ──► Elsa publishes, row Frozen + Ready     │                              │
    │                                    │                         │                              │
    │                 3 POST /api/v1/workflow-instances/save (SUBMIT)                                │
    │                   checks ──► IWorkflowStarter runs: InitializeTicket ──► stage_A            │
    │                                    │                         │                              │
    │                                    │      4 TicketReview creates a UserTask, workflow SLEEPS (saved in DB)
    │                                    │                         │ POST /api/v1/instance-management/tasks              │
    │                                    │                         │ POST /api/v1/instance-management/actions            │
    │                                    │      Elsa wakes the workflow, follows the port named after the button
    │                                    │                         │                              │
    │              5 Correction ◄────────┤ (button → Correction)   │                              │
    │   save SUBMIT (RESUBMIT) ─────────►│                         │                              │
    │                                    │      6 Fork: several stages at once, join All / Any    │
    │                                    │      7 End node: workflow Finished                     │
    │                                    │                        POST /api/v1/workflow-instances/get
```

## Where every file fits

| File | Stage |
|---|---|
| `ILWorkFlow.API/Program.cs` | 0 |
| `ILWorkFlow.API/Middleware/ApiServiceCollectionExtensions.cs` (`AddApi`) | 0 |
| `ILWorkFlow.API/Middleware/DevelopmentDatabaseExtensions.cs` | 0 |
| `ILWorkFlow.API/Middleware/SwaggerSnakeCase.cs` | 0 (Swagger only) |
| `ILWorkFlow.API/Middleware/ExceptionHandlingMiddleware.cs` | 8 |
| `ILWorkFlow.API/Middleware/WorkflowRequestGuard.cs` | 3, 7, 8 |
| `ILWorkFlow.API/Controller/WorkflowConfigurationController.cs` | 1, 2 |
| `ILWorkFlow.API/Controller/InstanceManagementController.cs` | 4 |
| `ILWorkFlow.API/Controller/WorkflowInstancesController.cs` | 3, 4, 5 (our data: draft, submit, actions, search) |
| `ILWorkFlow.Infrastructure/WorkflowInstances/WorkflowInstanceService.cs` | 3, 4, 5: saves instance data in our tables, then starts or resumes Elsa |
| `ILWorkFlow.Application/Rules/Instance*.cs`, `Validator/WorkflowInstances/*` | 3, 4, 5: instance number, section data checks, search values, what Elsa receives |
| `ILWorkFlow.API/Common/ApiResultHelper.cs` | 8 (response envelope) |
| `ILWorkFlow.Contracts/WorkflowConfigurations/Model/*` | 1 (the setup JSON) |
| `ILWorkFlow.Contracts/WorkflowConfigurations/Requests,Responses/*` | 1, 2 |
| `ILWorkFlow.Contracts/Tasks/Requests/TaskRequests.cs` | 4 |
| `ILWorkFlow.Contracts/Common/Result.cs` | 8 |
| `ILWorkFlow.Application/DependencyInjection.cs` (`AddApplication`) | 0 |
| `ILWorkFlow.Application/Validator/WorkflowConfigurations/*` | 1, 2 |
| `ILWorkFlow.Application/Interface/IWorkflowConfigurationService.cs` | 1, 2 |
| `ILWorkFlow.Application/Validator/Tickets/StartTicketRequestValidator.cs` | 3 |
| `ILWorkFlow.Application/Services/AssignmentResolver.cs` | 4 |
| `ILWorkFlow.Application/Validator/Tasks/TaskDecisionValidator.cs` | 4, 5 |
| `ILWorkFlow.Application/Common/ConfigurationJson.cs`; `ILWorkFlow.Contracts/Common/Exception.cs` (`DomainException`) | all |
| `ILWorkFlow.Infrastructure/DependencyInjection.cs` (`AddInfrastructure`) | 0, 9 |
| `ILWorkFlow.Infrastructure/Configuration/WorkflowConfigurationService.cs` | 1, 2 |
| `ILWorkFlow.Infrastructure/Workflows/WorkflowDefinitionBuilder.cs` | 1 |
| `ILWorkFlow.Infrastructure/Workflows/Activities/InitializeTicket.cs` | 3 |
| `ILWorkFlow.Infrastructure/Workflows/Activities/TicketReview.cs` | 4, 5 |
| `ILWorkFlow.Infrastructure/Workflows/Activities/ParallelReview.cs` | 6 |
| `ILWorkFlow.Infrastructure/Workflows/Activities/TicketState.cs` | 3, 4, 5, 7 |
| `ILWorkFlow.Infrastructure/Workflows/TicketFormProvider.cs` | 4, 5 |
| `ILWorkFlow.Infrastructure/Workflows/SiblingTaskFinalizer.cs` | 6, 9 |
| `ILWorkFlow.Infrastructure/Authorization/WorkflowAccessService.cs` | 7 |
| `ILWorkFlow.Infrastructure/Authorization/WorkflowAccess.cs` | 3, 7 |
| `ILWorkFlow.Infrastructure/Authorization/Caller.cs` | 8 |
| `ILWorkFlow.Infrastructure/Authentication/UserTokenAuthentication.cs` | 8 |
| `ILWorkFlow.Infrastructure/Identity/ApproverDirectory.cs` | 1, 4 |
| `ILWorkFlow.Infrastructure/Persistence/WorkFlowDbContext.cs`, `changelog-files/` | 0, 1 |
| `ILWorkFlow.Infrastructure/Persistence/UserTasks/UserTaskPostgreSqlModel.cs` | 9 |

## Words used everywhere

- **Setup** (`WorkflowSetup`): the JSON a configurator writes: start stage, stages (each naming its groups), supervisor and observer groups.
- **Stage** (`StageDefinition`): one approval step with an assignment and buttons.
- **Action / button** (`StageAction`): a key such as `APPROVE` plus where the ticket goes next (`kind` + `stage_keys`, optionally chosen by `rules`).
- **Ticket**: one running Elsa workflow instance. Its ID is the instance ID.
- **Task**: an Elsa user task (an inbox item). Every stage visit creates a new task with a new ID.
- **Snapshot**: the setup JSON embedded in the generated flowchart, so a running ticket never sees later edits.
