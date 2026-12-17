# Stage 0: Startup

**File:** `ILWorkFlow.API/Program.cs`. It runs once when the API starts.

## 1. Settings are loaded (later sources win)

1. `appsettings.json`
2. `appsettings.{Environment}.json` (for example `appsettings.Development.json`)
3. User secrets (Development only; `Setup.ps1` writes them)
4. Environment variables, then command-line arguments

Two switches are read from these settings:

| Setting | Effect |
|---|---|
| `Kafka:Enabled` | Audit and search rows travel through Kafka (`AuditInfra`, `AuditConsumer`) instead of being written in the step. |

## 2. Startup refuses to run with unsafe secrets

- `Identity:Tokens:SigningKey` must be at least 32 characters (it signs Elsa login tokens).
- In Development, `Identity:Admin:Password` must be set.

## 3. Each layer registers its own services

```csharp
builder.Services.AddApplication();     // ILWorkFlow.Application/DependencyInjection.cs
builder.Services.AddInfrastructure(…); // ILWorkFlow.Infrastructure/DependencyInjection.cs
builder.Services.AddApi();             // ILWorkFlow.API/Middleware/ApiServiceCollectionExtensions.cs
```

| Method | Registers |
|---|---|
| `AddCore` | `WorkflowConfigurationValidator`, `AssignmentResolver` |
| `AddInfrastructure` | The Elsa engine (identity, management, runtime, workflows API, user tasks, flowchart, HTTP), the `WorkFlowDbContext`, task services (`TicketFormProvider`, `SiblingTaskFinalizer`), identity adapters (`ApproverDirectory`, user-token scheme), `WorkflowConfigurationService`, `WorkflowDefinitionBuilder`, `WorkflowAccessService` |
| `AddApi` | MVC controllers with snake_case JSON and string enums; the `WorkflowConfigurator` authorization policy |

## 4. Database

- `LogDatabaseSettings` (`DevelopmentDatabaseExtensions.cs`): logs which database is used. Nothing creates the database or our
  tables: create the `ilworkflow` database yourself and run `changelog-files/*.sql`; only Elsa migrates its own tables at startup.
- Elsa applies **its own** migrations during startup (schemas `Elsa`, `UserTasks`, identity tables).
- **Our** tables (schema `il_workflow`) are not migrated at startup: they are created and changed by the `changelog-files/*.sql` files, run in file-number order.

## 5. The request pipeline (order matters)

```
ExceptionHandlingMiddleware   turns thrown exceptions into 4xx responses          → stage 8
UseRouting
UseAuthentication             Elsa login tokens + optional user tokens             → stage 8
UseAuthorization
WorkflowRequestGuard          tenant rule                                          → stages 3, 7, 8
UseWorkflows                  Elsa's HTTP workflow middleware
UseSwagger + UseSwaggerUI + "/" redirect   (Development; Swashbuckle, snake_case from our JSON options)
MapControllers                every /api/v1 endpoint (Elsa's own /elsa/api is not mapped)
```

Every request passes through `ExceptionHandlingMiddleware` first, so any code further in can simply `throw Errors.NotFound("Workflow instance", number)` (or any `DomainException`).
