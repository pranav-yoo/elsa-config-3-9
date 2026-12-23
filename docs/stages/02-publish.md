# Stage 2: Publish

`POST /api/v1/workflow-configurations/publish` with `{ "workflow_definition_id": "...", "workflow_version": 1 }`
→ `WorkflowConfigurationController.Publish` → `WorkflowConfigurationService.PublishAsync`.

## Step by step

1. Transaction + advisory lock on the definition ID; re-read the row inside the lock.
2. Already `Ready`? Return it unchanged (publishing twice is harmless).
3. Re-run `WorkflowConfigurationValidator`: an approver may have lost a role since the draft was saved.
4. Load the Elsa draft and compare its hash with `DefinitionHash`: different → **409** "changed outside this API".
5. `publisher.PublishAsync` (Elsa). If Elsa rejects the definition → **400** with Elsa's messages.
6. Update the row: new hash, `Frozen = true`, `Ready = true`, `Revision++`.
7. Set its attribute configuration version's `status` to `ACTIVE`. Commit. Unpublishing sets it to `INACTIVE`, unless another
   version published earlier uses the same one (its tickets may still run).

## What the flags mean

| Flag | Set when | Used by |
|---|---|---|
| `Ready` | Publish succeeded; cleared when a newer version is published or this one is unpublished | Ticket start (stage 3) refuses unpublished versions |
| `Frozen` | Publish succeeded; cleared only by unpublishing (`UnpublishAsync`), which needs no running or pinned instance | Saving refuses to edit it, even after Elsa retracts it when a newer version is published |
| `DefinitionHash` | Every save and publish | Publish and ticket start detect outside edits |

## Versions

Once published, a version never changes while anything can use it: changes go into the next version (save with the
definition ID only), and unpublishing is refused while an instance runs on the version or is pinned to it. Running tickets keep the version they started with: the setup is embedded in
their flowchart (the snapshot), and ticket start pins the exact version (stage 3).
