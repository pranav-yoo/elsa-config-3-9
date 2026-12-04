# Coding standards

Read during review. Each rule is a judgement call that no build, test or linter makes.

## Persisted shapes break running tickets

A published workflow and every open task keep snapshots that the next deploy reads back:

- the configuration contract: field names and enum values (`WorkflowSetup` and the types under it)
- the task snapshot (`TaskSnapshot`), which is also each task's form binding
- the ticket record's output keys (`TicketState`)
- the activity types, inputs and expression types inside the generated definition (`WorkflowDefinitionBuilder`)

When a change alters any of these, the PR description calls it breaking and names the plan: reset the dev database,
migrate the stored JSON, or read both shapes. In this repo, removing JavaScript expressions, renaming `key` to
`stage_key` and changing the task form binding each broke tickets that were already running.
