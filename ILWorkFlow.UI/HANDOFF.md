# Handoff: ilworkflow task UI (Angular 19)

Goal: a small Angular app for the ilworkflow API (Elsa 3.10, `http://localhost:5000`, Development mode).
A header dropdown lists Elsa users. Picking one creates that user's token and loads their tasks.
Each task opens in a side panel where the user claims, approves, rejects, reassigns or releases it.

This repo folder (`ILWorkFlow.UI/`) already contains a working implementation. Rebuild it from this spec, or extend it.

## Stack and rules
- Angular 19, standalone components, signals, new control flow (`@if`, `@for`). No NgModules.
- Component-based: every component has its own `.ts`, `.html` and `.scss` (`styleUrl`). SCSS only.
- Shared colours live in `src/styles/_variables.scss` (ICICI theme: orange `#f37021`, maroon `#ae282e`). Components use `@use '../../styles/variables' as *;`.
- `ng serve --proxy-config proxy.conf.json` proxies `/elsa` and `/api` to `http://localhost:5000` (no CORS setup needed).
- Windows PowerShell blocks `npm.ps1`. Use `npm.cmd install` and `npm.cmd start`.

## Components
| Component | Job |
|---|---|
| `AppComponent` | Header, scope tabs, status chips, error box, all API orchestration |
| `UserSelectComponent` | Users dropdown. Input `users`, `selectedId`. Output `userChange` |
| `TaskTableComponent` | Table. Claim button on `Available` rows, Open button on `Assigned` rows. Outputs `claim`, `open` |
| `TaskDetailComponent` | Right-side drawer. Task info, submitted data, action buttons, input box, Submit, Reassign, Release, History |
| `ElsaService` | All HTTP calls and the token creation |

## Authentication (dev only)
The UI uses only `/api/*`; it never calls Elsa's own API.
1. Tokens: sign a JWT in the browser with Web Crypto (HS256). Header `{alg:"HS256",typ:"JWT"}`, payload `{email, iat, exp: now+3600}` (the user's email, their login), any key (the API does not check the signature; in production the company gateway validates the token). Send it as `Authorization: Bearer <token>`.
2. Users: `POST /api/v1/users/get` (body `{}` or `{role}`) with a token for `{email: "admin"}` returns `[{id, name, roles}]` (configurators and supervisors only).
3. Selecting a user: sign a token with that user's `email`.
4. Production must issue the token on a backend (your sign-in). Never ship the signing key in a browser.

## Task API (`/api/v1/instance-management/tasks`, all properties and query names are snake_case)
| Call | Notes |
|---|---|
| `POST /api/v1/instance-management/tasks` | Body `{scope, status?, page_no?, page_size?, sort_by? (created_at\|updated_at\|searchable attribute_key), sort_order? (Asc\|Desc), workflow_definition_id?, instance_number?, created_from?, created_to? (dates yyyy-MM-dd, inclusive, the instance's day raised), filters?}`. Returns a page `{items:[...], page_no, page_size, total_count}`; each item adds `instance_number` and `attributes` `[{sequence, attribute_key, display_name, value}]`. One item per instance, carrying its current task (`id` is empty if it has none). scope: Available, Pending (default), Running, Completed, All, each the same instances as the dashboard count of that name (Available and Pending always the caller's own; Running and Completed everyone's for a configurator or monitor, add `mine: true` for only their own); status: the status the row shows (Completed and Cancelled mean the whole instance) |
| `POST /api/v1/instance-management/tasks/get` `{task_id}` | Detail: `actions` (stage buttons, each `key`, `label`, `require_remark`), `allowed_actions` (both empty once the task has ended), `revision`, `data`, `form`, `workflow` |
| `POST /api/v1/instance-management/tasks/claim` | Body `{task_id, expected_revision, operation_id}` |
| `POST /api/v1/instance-management/tasks/release` | Same body |
| `POST /api/v1/instance-management/tasks/assign` | `{task_id, user_id, reason?, expected_revision, operation_id}` |
| `POST /api/v1/instance-management/actions` | Press a stage button: `{instance_number, action_key, remark?, row_version}`. The instance number is the task's `reference`; read `row_version` with `POST /api/v1/workflow-instances/get` first. Returns the instance (200). |
| `POST /api/v1/instance-management/task-filters` `{workflow_definition_id}` | `{scopes, statuses, sort_by: [created_at, updated_at, ...searchable attribute keys], sort_orders: [Asc, Desc], attributes: [{attribute_key, display_name, data_type, domain_values ([] for a Dropdown, to fill from its master; null otherwise)}]}`; a filter is `{attribute_key, value}` (number: exact; text: the whole value, any case; Dropdown: the code) |
| `POST /api/v1/instance-management/dashboard-count` `{workflow_definition_id?}` | `{workflows: [{workflow_definition_id, workflow_name, available_count, pending_count, running_count, completed_count}]}`: available (in my bucket) and pending (I hold it) are always my own; running (open, not waiting for me) and completed are what I raised or worked on, plus everyone's in workflows I monitor (a configurator: every workflow). An instance waiting for me is never also running. available is null when my role cannot claim |

- Task commands (claim, release, assign) return 202 (accepted; wait about 1.2 s then reload) or 400 (conflict; reload and retry). An action returns the instance, or 400 when `row_version` is stale (read the instance again).
- `operation_id` is a fresh GUID per call (`crypto.randomUUID()`). `expected_revision` is the task's `revision`; read the task right before sending.
- Responses are snake_case. `ElsaService` converts keys to camelCase with a recursive `camel()` helper, except `data` (ticket attributes such as `claimAmount` keep their names). Components only see camelCase.
- Example task keys after conversion: `id, title, summary, status, assignee{displayName}, workflowInstanceId, createdAt, revision, actions[{key,label,requireRemark}], allowedActions[], data, workflow{definitionName}`.

## Behaviour
- **Tabs** (scope): Pending, Available, Running, Completed, All.
- **Status chips** (all tabs): Assigned, Available, Completing, Completed. A chip is sent as `&status=`. It overrides the tab default (assigned tab sends `Assigned`, available tab sends `Available`). Clicking the active chip clears it.
- **Table columns**: name, status, data (JSON), assignee (show `assignee.displayName`, not the object), workflow instance, created, actions.
- **Claim**: only on `Available` rows. After claiming, switch to the assigned tab.
- **Open** (assigned rows, or click the row): `POST /api/v1/instance-management/tasks/get` then open the drawer. Also load events (ignore failures).
- **Drawer**:
  - Shows summary, workflow name, reference, assignee, revision and the submitted `data` as key/value rows.
  - **Decision**: one button per `actions` entry (`key`, `label`), keys sent exactly as given (for example `Approve`, `Reject`, `REFER_UW`). `allowed_actions` holds permissions (`release`, `complete`, `assign`...). A decision button is enabled when `allowed_actions` contains `complete`. Observers get disabled buttons.
  - Choosing a button shows an input box. Submit stays disabled until a button is chosen.
  - **Submit** reads the task again (fresh revision), posts complete, closes the drawer, waits 1.2 s, reloads the list.
  - **Release** (footer) shows when `allowed_actions` has `release` (only for whoever holds the task). **Reassign** (user select + reason) shows when it has `assign`.
  - **History** lists events (type, time, reason).
  - Errors from the server are shown inside the drawer.

## Action remarks (server validation)
| Action key (case-insensitive match in UI) | `remark` |
|---|---|
| any action with `require_remark: true` in tasks/get (`require_reason` in the configuration) | required and non-empty |
| RESUBMIT | not an action: the requester corrects with `POST /api/v1/workflow-instances/save` (`save_type: SUBMIT`, the whole data, `instance_number`, `row_version`) |
| any other key | optional |

## Files
```
proxy.conf.json            /elsa and /api -> :5000
angular.json               scss, styles src/styles.scss
src/styles.scss            global reset + body
src/styles/_variables.scss theme tokens
src/main.ts                bootstrapApplication(AppComponent, [provideHttpClient()])
src/app/elsa.service.ts    auth, API calls, camel()
src/app/app.component.*    root
src/app/user-select/*
src/app/task-table/*
src/app/task-detail/*
```

## Run
```powershell
cd ILWorkFlow.UI
npm.cmd install
npm.cmd start        # http://localhost:4200, API must be running in Development on :5000
```

## Known gaps
- The exact shape of event items is a guess (`type`, `createdAt`, `reason`). Check one real `/events` response and adjust `eventText()`.
- Resubmit takes attributes as JSON text, not a generated form.
- Not tested against the live API yet. The build passes.

## Pending: member groups (API changed)

Configurations now name member groups instead of users: `assignment.groups`, `monitor_groups` and `requester_groups`
(see the README, "Groups and users"). Users have exactly one role (`role`); monitors can search instances with
`POST /api/v1/workflow-instances/search` and list an instance's tasks with the task list's `instance_number` filter. This UI does not edit configurations,
so nothing breaks; group and user management screens (`GET`/`POST /api/v1/groups`, `GET`/`POST /api/v1/users`) are still to
be built. Task inboxes are unchanged: group members see a group's tasks under "available" and claim them.
