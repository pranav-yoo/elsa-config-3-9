# Four-project architecture

```text
API -> Application -> Infrastructure -> Contracts
API -> Infrastructure, Contracts
```

The layout follows the office ILWorkFlow solution so it can be copied in (see `MIGRATION.md`). References: API → Application → Infrastructure → Contracts.

- **Contracts:** the public shape of the API, no dependencies, one folder per feature (`WorkflowConfigurations/` with the workflow model, `WorkflowInstances/`, `Tasks/`, `DashboardLayouts/`, `Tickets/`, `Users/`, `Roles/`, `Groups/`). `SharedContracts/Result`, `Common/Exception` (`DomainException`), `Enums/WorkFlowEnum` (`ErrorCode`) and `WorkFlow/` (attribute configuration contracts) are the office's files. Exception: the task list item (`TaskListItem`) extends Elsa's `UserTaskSummary`, so it lives in Infrastructure (`Persistence/UserTasks`).
- **Application:** one service per feature in `Services/` (request validation, permissions, the business flow) and its validators in `Validator/<Feature>/`. Services reach storage and Elsa only through Infrastructure's `I*Infra` interfaces. `DependencyInjection.cs`: `AddApplication()`.
- **Infrastructure:** `Services/*Infra` behind `Interface/` (EF rows, Elsa definition/instance/task calls; checks that must hold under a database lock stay with the lock). `Workflows/`: the definition builder, Elsa activities, the task form provider and `Rules/` (the pure rules Elsa runs: `RuleEvaluator`, `ForkTopology`, `AssignmentResolver`, `InstanceData`, ...). Authentication, Authorization, Identity and Groups are Elsa extension points. `Persistence/`: `WorkFlowDbContext`, `Entities/`, `UserTasks/`. `DependencyInjection.cs`: `AddInfrastructure()`.
- **API:** `Controller/`, `Common/` (`ApiResultHelper` builds every `Result<T>`), `Middleware/` (error handling, request guard, `AddApi()`, dev database). `Program.cs` calls `AddApplication()`, `AddInfrastructure()` and `AddApi()`, then builds the pipeline.

No generic repository wrappers, mediator pipeline or replacement task tables were added. EF/Elsa-dependent orchestration stays behind the application service port.

Run `dotnet run --project ILWorkFlow.API --launch-profile http`. API owns settings and launch profiles. Root setup/token scripts now target that project. The user-secret ID remains ilworkflow-elsa-local.

Infrastructure uses namespace ILWorkFlow.Infrastructure.* (assembly ILWorkFlow.Infrastructure). Elsa identifies the custom activities by their `[Activity]` type names (`Tickets.TicketReview`, ...), not by CLR namespace. Migration identifiers/schemas stay unchanged.
