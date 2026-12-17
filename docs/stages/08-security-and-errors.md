# Stage 8: Security and errors

## Who is calling: authentication

| Token | Where it comes from | Handled by |
|---|---|---|
| Development token | `POST /api/v1/auth/token` with the user's email and password (`AuthController`, 404 outside Development); signed by Elsa's `IAccessTokenIssuer` | Elsa's default JWT handler |
| User token | Validated by the company gateway in front of this API (the signature is not checked again here), carries `uid`, `email` or `name` (tried in that order; email lowercased, name as sent, both matched against the Elsa user name: the user's email, or an older user's login name) | `UserTokenAuthentication` |

`UserTokenAuthentication` has three parts:
- `AddUserTokenAuthentication`: registers the `UserToken` scheme. It reads the token without checking its signature: the gateway did that, so the API must only be reachable through the gateway.
- `IsUserToken`: routes a token with `uid` (or `name`/`email` from another issuer) to this scheme; everything else stays with Elsa.
- `UseElsaUserClaimsAsync`: finds the Elsa user and **replaces** the token's claims with that user's ID, roles and permissions.
  Roles or "admin" claims inside the token are ignored.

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

`WorkflowRequestGuard` keeps two rules for every request: a `tenant` claim on `/api/*` returns 403 (this version supports the
default organization only), and in Swagger preview every write except login returns 503.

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
