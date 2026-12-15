# Glossary

Domain terms used in code and docs. Keep names in code matching these.

- **Configuration (setup)**: one version of a workflow as a configurator writes it: start stage, stages, supervisors and declared attributes (`WorkflowSetup`). A published version never changes.
- **Workflow master**: the office application's own list of workflows. Unrelated to a configuration; the two never share names.
- **Stage**: one approval step; each visit creates one review task.
- **Workflow instance**: our record of one request through a workflow, from its first draft to its end; it holds the attribute values. Not Elsa's `WorkflowInstance`.
- **Instance number**: a workflow instance's identity, year, month and a counter that restarts monthly (`2612000001`).
- **Elsa instance**: the Elsa run behind a workflow instance, started by its first submit; it routes, it does not own the data. Current code calls it "Ticket".
- **Ticket**: one run of a published configuration (an Elsa workflow instance), started with `POST /api/v1/tickets`.
- **Ticket record**: what a ticket holds (requester, current stage, last decision, attributes with revisions), kept in the workflow output. Only `TicketState` knows its keys.
- **Ticket intake**: the rules for starting and reading a ticket (`TicketService`).
- **Attributes**: a ticket's business data; only the keys the configuration declares, each of its type. A workflow instance owns the values (section data in our tables); its Elsa instance keeps a routing copy of the declared ones, which each submit or action replaces as the next revision.
- **Dashboard layout**: the order in which a workflow's dashboard attributes (those marked for dashboard) appear beside each task, one per workflow and attribute configuration version, shared by every user. Fixed once that attribute configuration is active.
- **Task snapshot**: what a review or correction task carries from creation to completion: setup version, stage, task kind, assignment and display names (`TaskSnapshot`). It is the task form's binding.
- **Route**: where a ticket goes when a button is pressed: `kind` plus `stage_keys`, from the action or from its first matching rule.
- **Fork topology**: the parallel forks of a configuration: fork routes, their branch stages and the one join stage they lead to (`ForkTopology`).
- **Task outcome**: how a task command (claim, release, assign, complete) ends as an HTTP answer (`TaskOutcomes`).
- **Member group**: a named, changeable set of users with a server-generated id. A configuration names groups, not individual users (the one exception: a Specific rule's assign_to user). A group grants nothing by itself; the list that names it decides what its members may do. Soft-deleted groups stop granting anything.
- **Stage groups**: the groups whose members review a stage (claim and complete its tasks). A Specific rule assigns the task to one of these members.
- **Monitor groups**: a workflow's groups whose members may watch it: read every ticket and task. What else they may do comes from their role.
- **Requester groups**: a workflow's groups whose members may raise tickets for it; when none are given, anyone whose role may submit.
- **Role**: what a user may do, as Elsa permissions; each user has exactly one. The groups a workflow names decide where it applies.
- **Requester (role)**: raises tickets and corrects their own.
- **Viewer (role)**: reads the tasks of their stages and of the workflows they monitor; never claims.
- **Agent (role)**: a Requester who also claims and completes the tasks of their stages.
- **Supervisor (role)**: in workflows they monitor, reads, assigns, releases and cancels tasks; never completes. No access elsewhere.
- **Configurator (role)**: the administrator; everything, in every workflow.
