# Stage 6: Parallel fork and join

A route (an action's own or a rule's) with `kind: Stage` and **two or more** `stage_keys` is a **fork**: all those stages (the **branches**) open at the same time.
Every branch leads to one **join** stage, which says whether to wait for `All` branches or `Any` one.
Try it with [Fork-Join-Example.http](../../Fork-Join-Example.http) or [Parallel-Approvals.http](../../Parallel-Approvals.http).

```json
{ "action_key": "P", "actions": [ { "action_key": "SEND", "kind": "Stage", "stage_keys": ["Q", "R"] } ] },
{ "action_key": "Q", "actions": [ { "action_key": "APPROVE", "kind": "Stage", "stage_keys": ["J"] },
                          { "action_key": "REJECT",  "kind": "End" } ] },
{ "action_key": "R", "actions": [ ...same shape... ] },
{ "action_key": "J", "join": "All", "actions": [ ... ] }
```

## Validation: `WorkflowConfigurationValidator.CheckForks`

| Step | Rule |
|---|---|
| `CheckActions` | A fork is a `Stage` route; `Correction` takes exactly one stage key |
| `CheckForkShapes` (uses `ForkTopology`, shared with the builder) | A stage is a branch of only one fork. A branch's routes each have one stage key, go only to the join stage or `End` (never Correction), and all branches reach the **same** join stage. That join stage must set `join` |
| `CheckJoinSettings` | `join` is only allowed on a stage that a fork leads to |
| `CheckOnlyReachableThroughFork` | A branch is entered only by its own fork, and a join only from its branches |
| (end) | The start stage cannot be a branch or a join |

## Built in stage 1

The branches get **no flowchart node of their own**. They live inside one `ParallelReview` node:

```
stage_P ──SEND──► fork_P_SEND ──Continue──► stage_J
                  (Q and R inside) └──End──► end
```

## At runtime: `ParallelReview` (`Infrastructure/Workflows/Activities/ParallelReview.cs`)

1. `ExecuteAsync` schedules every branch (`TicketReview` children) at once. Each one creates its own task (stage 4).
2. Each time a branch task completes, `OnBranchCompletedAsync` checks the pressed button:
   - It goes to `End` → the fork completes with outcome **End**, and the ticket ends.
   - Otherwise one more branch has "arrived". `Any`: complete with **Continue** now. `All`: complete when every branch has arrived.
3. Completing the fork cancels the branches still open, and their tasks are closed right away by `SiblingTaskFinalizer` (below).

## `SiblingTaskFinalizer`

It is registered as Elsa's `IUserTaskWorkflowResumer`. After Elsa's own resumer runs, it looks at the ticket's still-open tasks;
any task whose bookmark no longer exists (because the fork cancelled it) is closed immediately with
`IUserTaskProjectionService.FinalizeBookmarkRemovalAsync`. Without it, a cancelled task stays `Assigned` in people's inboxes until
Elsa's periodic reconciliation worker runs. This was verified again on Elsa 3.10.3 (stage 9).
