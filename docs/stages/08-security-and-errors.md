# Stage 8: Security and errors

## Who is calling: authentication

| Token | Where it comes from | Handled by |
|---|---|---|
| Elsa login token | `POST /elsa/api/identity/login` (Development only; the guard returns 404 elsewhere) | Elsa's default JWT handler |
| User token | Signed by your own system with `UserToken:SigningKey` (HS256), carries `uid`, `name` or `email` (name and email are matched against the Elsa user name) | `UserTokenAuthentication` |

`UserTokenAuthentication` has three parts:
- `AddUserTokenAuthentication`: registers the `UserToken` scheme (only when a signing key is configured).
- `IsUserToken`: routes a token with `uid` (or `name`/`email` from another issuer) to this scheme; everything else stays with Elsa.
- `UseElsaUserClaimsAsync`: finds the Elsa user and **replaces** the token's claims with that user's ID, roles and permissions.
  Roles or "admin" claims inside the token are ignored.

## What they may do: permissions

Permissions come from Elsa roles and are read by `PermissionChecks` (`Infrastructure/Authorization/PermissionChecks.cs`).
The sample roles are created by [Authentication.http](../../Authentication.http):

| Role | Permissions | Can |
|---|---|---|
| `Configurator` | `workflows/definitions:*` | Save, validate and publish configurations (`IsConfigurator`: definitions `write`) |
| `Requester` | `workflows/definitions:execute`, `user-tasks:view/complete` | Submit tickets, resubmit corrections |
| `Approver` | `user-tasks:view/claim/complete` | Be a stage member and handle tasks |
| `workflow_supervisor` | `user-tasks:view/assign` | See and reassign tasks of workflows that list them |
| `Supervisor` / `admin` | `user-tasks:supervise` / `*` | Everything (`IsSupervisor`) |

## The guard: `WorkflowRequestGuard` (in front of `/elsa/api/*`)

An **allow-list**: only these Elsa endpoints are reachable; every other one returns 404, including any endpoint a future Elsa
version adds. Tasks go through `/api/tasks`.

| Endpoint | Rule |
|---|---|
| `POST workflow-definitions/{definitionId}/execute` | Signed in; stage 3 checks, then the body is rewritten |
| `GET workflow-instances/{id}`, `GET/POST workflow-instances/{id}/journal` | Supervisors: any instance. Others: only if `WorkflowAccessService` allows (stage 7) |
| `identity/*` | Development only |

The check uses the matched endpoint's **route template** (`elsa/api/workflow-instances/{id}`), not the raw URL, so casing such
as `/ELSA/API/USER-TASKS` or odd IDs cannot skip it. Also: any `tenant` claim returns 403 (this version supports the default
organization only), and in Swagger preview every write returns 503.

## Errors: `ExceptionHandlingMiddleware`

Code anywhere can `throw`; this middleware turns known exceptions into responses:

| Exception | HTTP | `code` |
|---|---|---|
| FluentValidation `ValidationException` | 400 | `validation_failed` (+ `errors[]`) |
| `ApiException(status, message)` | that status | `request_rejected` |
| Elsa `UserTaskRevisionConflictException` | 409 | `revision_conflict` |
| PostgreSQL unique violation | 409 | `operation_conflict` |
| EF `DbUpdateConcurrencyException` | 409 | `revision_conflict` |
| `BadHttpRequestException` | its status | `invalid_request` |
| `JsonException` | 400 | `invalid_json` |

Under `/api/*` the body is the `Result` envelope (`ApiResultHelper.WriteErrorAsync`):
`{ trace_id, status_code, messages: ["…"], data: { code, errors? } }`. Under `/elsa/api/*` it is `{ code, message }`.
Model-binding errors on `/api/*` (missing required fields, unknown enum values) are answered by ASP.NET before our code runs,
as standard ProblemDetails.
