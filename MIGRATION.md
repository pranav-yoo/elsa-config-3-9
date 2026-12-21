# Copying this engine into the office ILWorkFlow solution

This repo uses the office solution's layout: the same four projects, folder names and namespaces (`ILWorkFlow.*`), and the same
references:

```
API → Application → Infrastructure → Contracts
```

Most folders paste in whole. The few files that need a hand merge are listed in each section below.

Legend:
- **Copy**: paste the file or folder as is.
- **Merge**: combine it with the office file of the same name.
- **Skip**: the office already owns it. The copy here exists only so this repo builds.

## 0. Before you start

- Move the office solution to **Elsa 3.10.3** (every `Elsa.*` package on the same version).
- Office `Contracts/Enums/WorkFlowEnum.cs`: make sure `ErrorCode` contains `Validation`, `NotFound`, `Forbidden`, `Conflict` and
  `ServiceUnavailable`. Add the ones it lacks; these are the only codes this engine raises.
  The middleware maps `Validation` to 400, `NotFound` to 404, `Forbidden` to 403, `ServiceUnavailable` to 503, and every
  other code to 409.
- Office `Services/AttributeConfigurationInfra.SaveAsync` throws `ArgumentException` and `InvalidOperationException`. Our
  middleware does not map those (the framework throws them too, so mapping them would leak internal messages), and
  they would become 500s. Change them:
  - `throw new ArgumentException("configuration is required.")` → `throw Errors.Validation("configuration is required.", "configuration")`
  - `throw new InvalidOperationException("Attribute configuration is frozen ...")` → `throw Errors.Conflict(ErrorCode.Conflict, "Attribute configuration is frozen ...")`
- Remove the office `ActorContext` / `ActorContextMiddleware`. This engine reads the caller's email from the company package's
  `IILAuthNUser` (`API/Middleware/CallerAuthentication.cs`, `Infrastructure/Authentication/ElsaUserPrincipal.cs`,
  `Infrastructure/Authorization/Caller.cs`); see
  "Authentication" below.

### Authentication

The company gateway authenticates; this API only reads **who** is calling. Elsa's own authentication is not used (no
`UseDefaultAuthentication`, no `Identity:Tokens`, no signing key).

1. **The company auth package supplies the email**: `CallerAuthentication` calls `IILAuthNUser.GetEmail()`. Reference
   the package, add its `using` in `CallerAuthentication.cs`, and register `IILAuthNUser` the way the office does. No
   ASP.NET authentication or authorization package is used.
2. **That email must be an Elsa user's name.** Users saved through `POST /api/v1/users` already are (their email is their
   login). Users created before that keep their old login until re-saved once with `emp_id` and `email`; until then their
   token returns 401.
3. **The API must be reachable only through the gateway.** It does not check token signatures (the gateway does), so a
   direct caller could claim any email.
4. **Access rules** are attributes read by `CallerAuthentication`: every `/api` endpoint needs a user unless marked
   `[AnonymousEndpoint]` (the Development login and `/api/v1/users`); `[ConfiguratorOnly]` answers 403 to non-configurators.
5. **Skip the Development login**: `API/Controller/AuthController.cs`, `Infrastructure/Authentication/UserTokenIssuer.cs`,
   `Infrastructure/Interface/IUserTokenIssuer.cs` and `Contracts/Users/TokenContracts.cs`, and remove
   `services.AddScoped<IUserTokenIssuer, UserTokenIssuer>()` from `DependencyInjection.cs`.
6. Roles and permissions always come from the Elsa user (`Identity` stores users, password hashes and roles), never from
   the token: a "roles" or "admin" claim in the company token is ignored.

## 1. ILWorkFlow.Contracts

| Path | Action |
|---|---|
| `DashboardLayouts/`, `Groups/`, `Roles/`, `Tasks/`, `Tickets/`, `Users/`, `WorkflowConfigurations/`, `WorkflowInstances/` | Copy (new folders) |
| `SharedContracts/Result.cs` | Skip (the office file, verbatim) |
| `Common/Exception.cs` (`DomainError`, `DomainException`, `Errors`) | Skip (office file) |
| `Enums/WorkFlowEnum.cs` | Skip (a stand-in that holds only our error codes; see step 0) |
| `WorkFlow/AttributeConfigurationContracts.cs` | Skip (office file). It was transcribed from a photo, so diff it against the real file. Our code reads only `AttributeKey`, `DataType`, `IsMandatory`, `IsSearchable` and `ApplicableInWorkflow` of `AttributeConfigurationAttribute`, plus the section and sub-section layout. |
| `GlobalUsings.cs` | Merge (or copy if the office project has none) |

## 2. ILWorkFlow.Infrastructure

| Path | Action |
|---|---|
| `Authentication/`, `Authorization/`, `Groups/`, `Identity/`, `Workflows/` (with `Activities/` and `Rules/`) | Copy (new folders) |
| `Common/ConfigurationJson.cs` | Copy (next to the office `ActorContext` and `Formatting`) |
| `Interface/*` (all of ours: `I*Infra`, `IAttributeConfigurationLookup`, `ITaskPermissions`, `IMemberGroups`, `IAssignmentLoad`) | Copy. They don't clash with the office `IAttributeConfigurationInfra` or `IWorkflowInfra`. |
| `Services/*` (all of ours: `*Infra`, `AttributeConfigurationLookup`), except `DevAttributeConfigurationSeed.cs` and its `Interface/IDevAttributeConfigurationSeed.cs` (Skip; remove their registration from `DependencyInjection.cs`) | Copy. `WorkflowConfigurationVersionInfra` is named that way so it doesn't clash with the office's unrelated `WorkFlowConfigurationInfra`. |
| `Persistence/Entities/MemberGroup.cs`, `WorkflowConfiguration.cs`, `WorkflowInstanceRecord.cs`, `DashboardLayoutRecord.cs`, `UserRecord.cs` | Copy |
| `Persistence/Entities/AttributeConfiguration.cs` | Skip (office entity) |
| `Persistence/UserTasks/` | Copy (Elsa user tasks on PostgreSQL; `ElsaTaskQuery` binds Elsa 3.10.3 internals and fails at startup if the Elsa version differs) |
| `Persistence/WorkFlowDbContext.cs` | **Merge**. Add our `DbSet`s (`WorkflowConfigurations`, `MemberGroups`, `MemberGroupUsers`, `WorkflowInstances`, `StageSubmissions`, `InstanceSearchIndex`, `DashboardLayouts`, `Users`) and their `OnModelCreating` blocks to the office context (`instance_number_counters` is used through raw SQL, so it needs no `DbSet`). Leave out our `AttributeConfiguration` block: the office maps that table already. |
| `DependencyInjection.cs` | **Merge**. Ours is `AddInfrastructure(configuration, environment)`: Elsa, its PostgreSQL persistence, identity, user tasks, our DbContext, and every Infra. Paste its body into the office method, or keep ours as a second method and call both. |
| `GlobalUsings.cs` | Merge |
| `ILWorkFlow.Infrastructure.csproj` | **Merge** the package references: `Elsa`, `Elsa.Persistence.EFCore.PostgreSql`, `Elsa.Http`, `Elsa.Identity`, `Elsa.UserTasks`, `Elsa.UserTasks.Persistence.EFCore.PostgreSql` (all the same version: 3.10.3 here; also tested on 3.11.3), `Confluent.Kafka` 2.12.0 (the Kafka audit), `DistributedLock.Postgres` 1.3.2 (Elsa's locks in PostgreSQL, not files under `App_Data/locks`, which a container cannot write), `FluentValidation` 12.1.1, and `<FrameworkReference Include="Microsoft.AspNetCore.App" />`. Infrastructure references only Contracts. |

## 3. ILWorkFlow.Application

| Path | Action |
|---|---|
| `Services/*` (`WorkflowConfigurationService`, `WorkflowInstanceService`, `TaskService`, `DashboardLayoutService`, `UserService`, `RoleService`, `GroupService`) | Copy. They don't clash with the office `AttributeService` or `WorkFlowService`. |
| `Interface/IWorkflowConfigurationService.cs` | Copy |
| `Validator/<Feature>/`, `Validator/ValidatorDependencyInjection.cs` | Copy. The office validators move here too, which you do yourself: register each in `AddValidatorDependencyInjection` (`AddApplication` calls it) and delete the old `API/Validator/ValidatorDependencyInjection.cs` and its `Program.cs` call. If the office relies on `AddFluentValidationAutoValidation()`, add it there too, but register validators one by one: scanning this assembly would make MVC try to build our validators, which take request data. |
| `Common/ValidationPatterns.cs` | Copy |
| `DependencyInjection.cs` | **Merge** (`AddApplication()`: our services plus `WorkflowConfigurationValidator`) |
| `GlobalUsings.cs` | Merge |
| `ILWorkFlow.Application.csproj` | **Merge**: a reference to Infrastructure, and `FluentValidation` 12.1.1 |

Two validators are in `Infrastructure/Workflows/Rules`, not here: `TaskDecisionValidator` and `TicketAttributesValidator`. Elsa's task form
provider runs them, and Infrastructure cannot reference Application.

## 4. ILWorkFlow.API

| Path | Action |
|---|---|
| `Controller/*` | Copy (no clash with the office `AttributesController` or `WorkFlowController`), **except** `DevController.cs` and `AuthController.cs`: Skip (the office gateway issues tokens; see "Authentication" for the files that go with `AuthController`). It exists only so the local samples can create attribute configurations, which the office API does. If an earlier copy brought `TasksController.cs` or `TicketsController.cs`, delete them. |
| `Common/ApiResultHelper.cs` | Copy, **replacing** the office one |
| `Common/TaskOutcomes.cs` | Copy |
| `Middleware/ExceptionHandlingMiddleware.cs`, `WorkflowRequestGuard.cs`, `ApiServiceCollectionExtensions.cs` (`AddApi`, includes `AddSwaggerGen`), `DevelopmentDatabaseExtensions.cs` | Copy (next to the office `ApiHealthCheck` and `CustomServices`). If an earlier copy brought `SwaggerSnakeCase.cs`, delete it. |
| `Program.cs` | **Merge**: |
| | • registrations: `AddApplication()`, `AddInfrastructure(...)`, `AddApi()`; |
| | • pipeline order: `ExceptionHandlingMiddleware`, `UseRouting`, `CallerAuthentication`, `WorkflowRequestGuard`, `UseWorkflows`, `UseSwagger`/`UseSwaggerUI` (Development), `MapControllers`. No `MapWorkflowsApi`; |
| | • the startup check for `Identity:Admin:Password` (Development). Elsa's authentication (`UseDefaultAuthentication`) and `Identity:Tokens` are not used: `IILAuthNUser.GetEmail()` identifies the user (`CallerAuthentication`). |
| | Keep the office NLog setup; our code logs through `ILogger`. |
| (first deployment) | **Bootstrap admin**: set `Identity:Admin:UserName` to your company email (lowercase) and `Identity:Admin:Password` (any temporary value, in `Confidential.json` or an environment variable, never in git). On start the API creates that user with the `admin` role (`*`, a configurator) in any environment; your company token then works for it. Once a real Configurator exists, comment out the BOOTSTRAP ADMIN block in `Infrastructure/DependencyInjection.cs` (or remove the password setting). |
| `appsettings.json` | **Merge** the keys: `ConnectionStrings:Elsa`, `Identity:Admin:UserName`, `Http:BaseUrl`, `Http:BasePath`, `Kafka` (`Enabled`, `BootstrapServers`, `Topic`, `GroupId`; SASL under `Kafka:Client` in Confidential.json) (drop `ElsaApi:Enabled` and `SwaggerPreview` if an earlier copy added them). Secrets go in `Confidential.json` or user-secrets, never in git. |
| `Samples/attribute-configuration.json` | Optional (used by the unit tests) |
| `GlobalUsings.cs` | Merge |
| `ILWorkFlow.API.csproj` | **Merge**: `Asp.Versioning.Mvc` and `Asp.Versioning.Mvc.ApiExplorer` 10.2.1, `Swashbuckle.AspNetCore` 11.0.1 |

## 5. Everything else

| Path | Action |
|---|---|
| `changelog-files/` | Copy and run in file-number order, except `05_attribute_configuration.sql` (the office owns that table; its status is already uppercase `ACTIVE` there). `06` gains a changeset that renames old `SUBMIT` audit rows to `#SUBMIT` and one that adds `stage_submissions.row_version` with its unique index (the Kafka audit); `07_dashboard_layouts.sql` and `08_users.sql` are new (`08` has two changesets: the table, then `mobile_no`). After `08`, existing users keep their old login until edited once with emp_id and email (their email becomes the login). See `changelog-files/README.md`. |
| `ILWorkFlow.UnitTests/`, `ILWorkFlow.Tests/` | Copy as new projects and add them to the solution |
| `ILWorkFlow.UI/` | Copy if you want the Angular task UI (it only calls the HTTP API) |
| `*.http` samples | Copy to the solution root (the live tests run them) |
| `GLOSSARY.md`, `docs/`, `CODING_STANDARDS.md` | Copy if useful |

## 6. Check

1. `dotnet build` on the office solution: no errors.
2. `dotnet test ILWorkFlow.UnitTests`.
3. Run the API in Development with PostgreSQL. Run the changesets, create the users from `Authentication.http`, then run
   `dotnet test ILWorkFlow.Tests`. The configuration samples need attribute configuration version 1 saved for their
   definition first, through the office attribute configuration API.
