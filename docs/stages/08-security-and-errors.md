# Stage 8: Security and errors

## Who is calling: authentication

| Token | Where it comes from | Handled by |
|---|---|---|
| Company token | Validated by the company gateway in front of this API (the signature is not checked again here); the company package's `IILAuthNUser.GetEmail()` gives the user's email, matched, lowercased, against the Elsa user name | `CallerAuthentication` (the only check; no ASP.NET authentication/authorization package, no Elsa authentication) |
| Development token | `POST /api/v1/auth/token` with the user's email and password (`AuthController`, 404 outside Development): an unsigned JWT with an `email` claim (`UserTokenIssuer`) | `CallerAuthentication` |

`CallerAuthentication` (`API/Middleware`), on every `/api` request with an endpoint:
- `[AnonymousEndpoint]` (the Development login, `/api/v1/users`): no 401; the user is still filled in when the token's
  email matches one, else the caller is anonymous. Saving users is open to anyone; listing them still checks permissions.
- Otherwise `ElsaUserPrincipal.FindAsync(IILAuthNUser.GetEmail())` finds the Elsa user and builds the request's claims from it:
  ID, roles, permissions, member groups. No email or no such user: 401. Roles or "admin" claims inside the token are ignored.
- `[ConfiguratorOnly]` on the controller or action: 403 unless `Caller.IsConfigurator`.

## What they may do: permissions

Permissions come from Elsa roles and are read by `Caller` (`Infrastructure/Authorization/Caller.cs`).
The sample roles are created by [Authentication.http](../../Authentication.http):

| Role | Elsa permissions | In a stage's `groups` | In `monitor_groups` |
|---|---|---|---|
| `Requester` | `workflows/definitions:view/execute`, `workflows/instances:view`, `user-tasks:view/complete` | — | read the workflow's tickets and tasks |
| `Viewer` | `workflows/instances:view`, `user-tasks:view` | read that stage's tasks | read the workflow's tickets and tasks |
| `Agent` | Requester's + `user-tasks:claim` | claim and complete | read the workflow's tickets and tasks |
| `Supervisor` | `workflows/instances:view`, `user-tasks:view/assign/cancel/update` (never `supervise`) | read that stage's tasks | read + assign, release, cancel (never complete) |
| `Configurator` | `*` (administrator) | everything, in every workflow | everything |

One role per user. The code checks permissions, never role names (`TaskPermissions`, `TaskAccessPolicy`). Elsa's own
`user-tasks:supervise` (all workflows) belongs to no role but the Configurator's `*`.

## Elsa's REST API is not offered

Elsa's `/elsa/api` endpoints are not registered (`UseWorkflowsApi`) or mapped. Clients use only our endpoints:
`/api/v1/workflow-configurations`, `/api/v1/workflow-instances`, `/api/v1/instance-management`, `/api/v1/dashboard-layouts` and `/api/v1/users` and `/api/v1/groups` (configurators manage both; supervisors may list users). Per-workflow rights come from
groups, not roles: `monitor_groups` and `requester_groups` in the configuration (`WorkflowAccess` for tickets,
`TaskAccessPolicy` for tasks).

`WorkflowRequestGuard` keeps one rule for every request: a `tenant` claim on `/api/*` returns 403 (this version supports the
default organization only).

## Errors: `ExceptionHandlingMiddleware`

Code anywhere can `throw`; this middleware turns known exceptions into responses:

| Exception | HTTP | `code` |
|---|---|---|
| FluentValidation `ValidationException` | 400 | `validation_failed` (+ `errors[]`) |
| `DomainException` (`ErrorCode`) | Validation 400, NotFound 404, Forbidden 403, ServiceUnavailable 503, any other code 409 | the code in snake_case (`not_found`, `conflict`, …) |
| Elsa `UserTaskRevisionConflictException` | 409 | `revision_conflict` |
| PostgreSQL unique violation | 409 | `operation_conflict` |
| EF `DbUpdateConcurrencyException` | 409 | `revision_conflict` |
| `BadHttpRequestException` | its status | `invalid_request` |
| `JsonException` | 400 | `invalid_json` |

Under `/api/*` the body is the `Result` envelope (`ApiResultHelper.WriteErrorAsync`):
`{ trace_id, status_code, messages: ["…"], data: { code, errors? } }`. Outside `/api/*` it is `{ code, message }`.
Requests ASP.NET cannot read (missing required fields, unknown enum names, wrong JSON types, a body that is not JSON) get
the same envelope with code `validation_failed` and one `{field, message}` per problem (`ApiResultHelper.InvalidRequest`, set as
`InvalidModelStateResponseFactory`). Every 400 has this shape.
