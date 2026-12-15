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
| `SwaggerPreview` (Development) | Documentation-only mode: Elsa keeps everything in memory and business requests return 503. |

## 2. Startup refuses to run with unsafe secrets

- `Identity:Tokens:SigningKey` must be at least 32 characters (it signs Elsa login tokens). In preview a random one is generated.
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

- `InitializeDevelopmentDatabaseAsync` (`DevelopmentDatabaseExtensions.cs`): in Development, creates the `ilworkflow` database if it is missing. Elsewhere the database must already exist.
- Elsa applies **its own** migrations during startup (schemas `Elsa`, `UserTasks`, identity tables).
- **Our** tables (schema `il_workflow`) are not migrated at startup: they are created and changed by the `changelog-files/*.sql` files, run in file-number order.

## 5. The request pipeline (order matters)

```
SwaggerSnakeCase          (Development) renames our schemas in swagger.json to snake_case
ExceptionHandlingMiddleware   turns thrown exceptions into 4xx responses          → stage 8
UseRouting
UseAuthentication             Elsa login tokens + optional user tokens             → stage 8
UseAuthorization
WorkflowRequestGuard          our rules in front of Elsa's /elsa/api endpoints     → stages 3, 7, 8
UseWorkflows                  Elsa's HTTP workflow middleware
UseSwaggerUI + "/" redirect   (Development)
MapControllers                /api/v1/workflow-configurations, /api/v1/instance-management/tasks
MapWorkflowsApi               /elsa/api/* (Elsa's own endpoints)
```

Every request passes through `ExceptionHandlingMiddleware` first, so any code further in can simply `throw Errors.NotFound("Workflow instance", number)` (or any `DomainException`).
