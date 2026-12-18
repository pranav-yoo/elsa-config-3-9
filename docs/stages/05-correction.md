# Stage 5: Correction (send back to the requester)

A button with `{ "kind": "Correction", "stage_key": "A" }` sends the ticket back to the requester. After they press
RESUBMIT, the ticket continues at stage `A`.

## Built in stage 1

`WorkflowDefinitionBuilder.CorrectionNode(fromStage, resumeAt)` adds one node per distinct (from, resumeAt) pair:

```
stage_D ──REJECT──► correction_D_D ──Resubmit──► stage_D
```

Two buttons on the same stage that send back to the same place share one correction node.

## At runtime

It is the same `TicketReview` activity, with input `correction = true`:

| | Review task | Correction task |
|---|---|---|
| Assigned to | The stage's groups (`AssignmentResolver`) | Always the requester |
| Title | Stage title | "Correct and resubmit: " + stage title |
| Buttons | The stage's actions | Only `RESUBMIT` |
| Form key | `review:<stage>` | `correction` |
| Allowed data | `reason`, `comment` | Only `attributes`: the whole new set, checked against the workflow's attributes (`TicketAttributesValidator`) |
| Outcome | The pressed key | `Resubmit` |

On RESUBMIT, `OnReviewCompletedAsync` calls `TicketState.AddAttributeRevision`:

```
attributes        = the new object
attributeRevision = previous + 1
attributeHistory  = [..., { revision, attributes }]
```

It is the same ticket (same instance ID); nothing restarts. Example: D → correction → D does not re-run stages B and C.

Try it with the "INSTEAD reject" requests in [Ticket-Workflow.http](../../Ticket-Workflow.http).
