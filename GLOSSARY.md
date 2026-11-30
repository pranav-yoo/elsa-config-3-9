# Glossary

Domain terms used in code and docs. Keep names in code matching these.

- **Configuration (setup)**: one version of a workflow as a configurator writes it: start stage, stages, supervisors and declared attributes (`WorkflowSetup`). A published version never changes.
- **Stage**: one approval step; each visit creates one review task.
- **Ticket**: one run of a published configuration (an Elsa workflow instance), started with `POST /api/tickets`.
- **Ticket record**: what a ticket holds (requester, current stage, last decision, attributes with revisions), kept in the workflow output. Only `TicketState` knows its keys.
- **Ticket intake**: the rules for starting and reading a ticket (`TicketService`).
- **Attributes**: a ticket's business data; only the keys the configuration declares, each of its type. A correction's resubmit replaces them as the next revision.
- **Task snapshot**: what a review or correction task carries from creation to completion: setup version, stage, task kind, assignment and display names (`TaskSnapshot`). It is the task form's binding.
- **Route**: where a ticket goes when a button is pressed: `kind` plus `stage_keys`, from the action or from its first matching rule.
- **Fork topology**: the parallel forks of a configuration: fork routes, their branch stages and the one join stage they lead to (`ForkTopology`).
- **Task outcome**: how a task command (claim, release, assign, complete) ends as an HTTP answer (`TaskOutcomes`).
