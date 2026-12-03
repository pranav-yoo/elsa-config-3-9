# Stage 8: Security and errors

## Who is calling: authentication

| Token | Where it comes from | Handled by |
|---|---|---|
| Elsa login token | `POST /elsa/api/identity/login` (only when `ElsaApi:Enabled`, which Development turns on) | Elsa's default JWT handler |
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
| `Approver` | `user-tasks:view/claim/complete` | Review the tasks of their groups (round robin and best available pick only approvers) |
| `Supervisor` / `admin` | `user-tasks:supervise` / `*` | Everything (`IsSupervisor`) |

## Elsa's REST API is off by default

`Program.cs` maps Elsa's `/elsa/api` endpoints only when `ElsaApi:Enabled` is true (Development turns it on for the local
login and sample users; a warning is logged if it is on elsewhere). Clients use only our endpoints:
`/api/v1/workflow-configurations`, `/api/v1/tickets`, `/api/v1/tasks` and `/api/v1/users` and `/api/v1/groups` (configurators manage both; supervisors may list users). Per-workflow rights come from
groups, not roles: `supervisor_groups` and `observer_groups` in the configuration (`TaskAccessPolicy`, `WorkflowAccessService`).

`WorkflowRequestGuard` keeps two rules for every request: a `tenant` claim on `/api/*` returns 403 (this version supports the
default organization only), and in Swagger preview every write except login returns 503.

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
