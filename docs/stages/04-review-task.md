# Stage 4: Review task

Each stage visit runs one `TicketReview` activity (`Infrastructure/Workflows/Activities/TicketReview.cs`).
It creates an Elsa **user task** (an inbox item with buttons), waits, and continues when someone presses a button.

## 4a. The task is created: `TicketReview.ExecuteAsync`

1. Reads the snapshot (`ConfigurationJson` input) and finds its stage (`StageKey` input).
2. Decides who gets the task with `AssignmentResolver.ResolveAsync`:

   | Situation | Result |
   |---|---|
   | No member has the `Approver` role (any more) | **Blocked**: no candidates, summary "Assignment blocked. Supervisor reassignment required." |
   | `Specific` and the owner is eligible | Assigned to the owner |
   | `Specific` and the owner is not eligible | Blocked |
   | `Bucket` with one eligible member | Assigned to that member (nothing to claim) |
   | `Bucket` with several | Unassigned; every eligible member can claim it |

   "Blocked" never means "approved": the task waits until a supervisor assigns it.
3. Saves one `TaskSnapshot` on the activity's context: setup version, stage key, correction flag, assignment and display names.
   The `UserTask` inputs read it, and it is the task form's binding, so `TicketFormProvider` validates the decision against it.
4. Sets workflow output `currentStage`.
5. Schedules its child `UserTask`. **The workflow now suspends**: Elsa saves it to PostgreSQL with a bookmark. No thread waits.

The `UserTask` properties are lambdas evaluated by Elsa when it materializes the task:

| Property | Value |
|---|---|
| `Title` | Stage title (or "Correct and resubmit: …", stage 5) |
| `CandidateGroups` | The resolved groups (`AssignmentResolver`); their members may claim the task |
| `MembershipResolutionMode` | `Live`: Elsa matches the user's `groups` claims (added by `GroupClaims` on every request) |
| `Assignee` / `CandidateUsers` | The person round robin or best available picked (or the requester, for a correction) |
| `Tags` | `observe:<group>` and `supervise:<group>`: read by `TaskAccessPolicy` to let observers read and supervisors assign, release and cancel |
| `Reference` | The ticket's `correlationId` |
| `TaskData` | The current `attributes` |
| `ActionDefinitions` | The stage's buttons (key + label), or only `RESUBMIT` for a correction |
| `Form` | Provider `configured-ticket`, key `review:<stage>` or `correction`, binding = the setup snapshot |

## 4b. People work on the task

Through `InstanceManagementController` (`/api/v1/instance-management/tasks`, `Result` envelope, snake_case). Elsa's own `/elsa/api/user-tasks` is not offered.

| Request | Purpose |
|---|---|
| `POST /api/v1/instance-management/tasks` | Lists instances from our table, one row each with its current task (`scope` Available = with a task I could claim, Pending = with a task I hold, Running and Completed = open and finished ones I took part in, All), matching the dashboard counts; Running and Completed add everyone's for a configurator or monitor unless `mine: true`, with filters, `instance_number` and dashboard attributes |
| `POST /api/v1/instance-management/tasks/get` (`{task_id}`) | Detail: `actions` (each `key`, `label`, `require_remark`), `allowed_actions` (both empty once the task has ended), `revision`, data |
| `POST /api/v1/instance-management/tasks/claim` / `release` (`{task_id, expected_revision, operation_id}`) | Take or give back a bucket task |
| `POST /api/v1/instance-management/tasks/assign` (adds `user_id`, `reason`) | Reassign (owner or supervisor) |
| `POST /api/v1/instance-management/actions` | Press a button on the instance: `{ instance_number, action_key, remark?, row_version }` (the holder of the stage's task) |

Every command sends `expected_revision` (optimistic concurrency: a stale revision is a conflict) and `operation_id`
(idempotency: retrying the same command with the same ID is safe). Commands return **202** when accepted (the next task may take a
moment to appear) or **400** with Elsa's conflict code. Elsa enforces who may do what (candidates, owner, supervisors), with `TaskAccessPolicy` adding the observer and supervisor groups.

## 4c. The answer is validated: `TicketFormProvider` → `TaskDecisionValidator`

Elsa calls the form provider on **every** completion, through either endpoint, so these rules cannot be skipped:

- `data` must be a JSON object.
- Review task: only string `reason` and `comment` fields; the action must exist on the stage; `require_reason` needs a non-blank reason.
- Correction task: see stage 5.

The rules come from the snapshot in the form binding, so a pending task keeps the rules it was created with.
Elsa itself also rejects a key the task does not offer (`invalid-action`).

## 4d. The workflow continues: `TicketReview.OnReviewCompletedAsync`

Elsa resumes the workflow through `SiblingTaskFinalizer` (which wraps Elsa's resumer; stage 6) and calls back into `TicketReview`:

1. Finds the pressed action, using the **configured** key whatever casing the client sent.
2. Sets workflow output `lastDecision` to that key.
3. Completes with an **outcome named after the key**, for example `APPROVE`, or `APPROVE:rule1` when one of the action's rules matches the ticket attributes (`RuleEvaluator.ChooseRoute`).
4. The flowchart follows the connection whose port has that name (built in stage 1) to the next stage, a correction, a fork or `end`.
