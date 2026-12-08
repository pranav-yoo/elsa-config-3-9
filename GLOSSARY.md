# Glossary

Domain terms used in code and docs. Keep names in code matching these.

- **Configuration (setup)**: one version of a workflow as a configurator writes it: start stage, stages, supervisors and declared attributes (`WorkflowSetup`). A published version never changes.
- **Attribute version**: one inserted attribute configuration (sections, subsections, attributes) of a workflow definition (`AttributeConfiguration`), numbered 1, 2, 3 ... per definition, with a server-generated `attribute_version_id`. Never edited: a change is a new version.
- **Stage**: one approval step; each visit creates one review task.
- **Ticket**: one run of a published configuration (an Elsa workflow instance), started with `POST /api/v1/tickets`.
- **Ticket record**: what a ticket holds (requester, current stage, last decision, attributes with revisions), kept in the workflow output. Only `TicketState` knows its keys.
- **Ticket intake**: the rules for starting and reading a ticket (`TicketService`).
- **Attributes**: a ticket's business data; only the keys the configuration declares, each of its type. A correction's resubmit replaces them as the next revision.
- **Task snapshot**: what a review or correction task carries from creation to completion: setup version, stage, task kind, assignment and display names (`TaskSnapshot`). It is the task form's binding.
- **Route**: where a ticket goes when a button is pressed: `kind` plus `stage_keys`, from the action or from its first matching rule.
- **Fork topology**: the parallel forks of a configuration: fork routes, their branch stages and the one join stage they lead to (`ForkTopology`).
- **Task outcome**: how a task command (claim, release, assign, complete) ends as an HTTP answer (`TaskOutcomes`).
- **Member group**: a named, changeable set of users with a server-generated id. A configuration names groups, not individual users (the one exception: a Specific rule's assign_to user). A group grants nothing by itself; the list that names it decides what its members may do. Soft-deleted groups stop granting anything.
- **Stage groups**: the groups whose members review a stage (claim and complete its tasks). A Specific rule assigns the task to one of these members.
- **Stage observer groups**: the groups that may read one stage's tasks.
- **Workflow supervisor groups**: the groups that may read, assign, release and cancel any task of a workflow, and read its tickets. Never complete.
- **Workflow observer groups**: the groups that may read every task and ticket of a workflow.
- **Overall supervisor**: Elsa's own manager role; sees and manages every workflow.
