---
labels: [wayfinder:map]
status: open
---
# Member groups, workflow supervisors and observers

## Destination

A decided spec, ready for `/to-spec`, for: member groups assignable per stage and resolved dynamically; per-workflow
supervisor groups (assign, release, ...) and observer groups (journey + task read for every stage); and the small
group/user management over Elsa users. Built on Elsa 3.10 user-task features wherever they exist; every piece of custom
logic is named and justified.

## Notes

- Standing preference: **Elsa first, least code.** For each decision, state what Elsa already does and only propose
  custom code for the gap.
- Elsa facts found while charting (Elsa.UserTasks 3.10.3, by reflection):
  - `UserTaskParticipantType { User, Group }`; `UserTaskMembershipResolutionMode { Live, Snapshot }` (we use Snapshot today, `TicketReview.cs`).
  - `UserTasksOptions.GroupClaimTypes` fills `UserTaskActor.Groups` from claims (`DefaultClaimsIdentityResolver`).
  - `IUserTaskParticipantDirectory.EnumerateGroupMembersAsync` (we already implement the directory: `IdentityParticipantDirectory`).
  - `IUserTaskAccessPolicy.AuthorizeAsync(task, actor, operation)`, operations: ReadSummary, ReadProtected, Claim, Release, Assign, UpdateScheduling, Complete, Cancel, Manage, IssueInvitation, RetryResolution.
  - `UserTaskQuery.WorkflowDefinitionId` exists; `UserTaskActor.IsManager` / role `user-tasks:manager` = the overall supervisor.
  - Elsa Identity has users and roles, **no groups**.
- Skills: grilling + domain-modeling for grilling tickets; `CODING_STANDARDS.md` persisted-shape rule applies to every contract change.
- Overall (global) supervisor stays Elsa's own; not redesigned here.

## Decisions so far

- [How do Elsa live group candidates behave end to end?](issues/01-elsa-live-group-candidates.md): native via CandidateGroups + Live; only gap is putting group claims on the user
- [Can Elsa's task access policy be extended per workflow?](issues/02-elsa-access-policy-seam.md): yes, one scoped decorator for per-task grants; lists need one small query method, never a manager scope

## Not yet specified




## Out of scope

- Changing Elsa's global supervisor / manager role.
- Nested groups (a group containing groups).
- Angular UI changes (group pickers, group and user management screens, supervisor inbox): the next effort.
- A separate supervisor/observer task inbox (`scope=supervised`): not in v1.

<!-- Resolved in one grilling session, 2026-12-02; full rationale in docs/adr/0001-member-groups-own-table-and-task-tags.md -->
- [What are member groups and who manages them?](issues/03-group-management-model.md): our table, server id (PK), unique name, soft delete; one upsert POST + GET ?id; Configurators manage groups AND users
- [What does the configuration name?](issues/04-contract-shape.md): groups only. Stage `groups` + `observer_groups`; workflow `supervisor_groups` + `observer_groups`; `members`/`supervisors` removed; dev-DB reset
- [How does a user's group membership reach Elsa?](issues/05-group-claims-source.md): IClaimsTransformation adds `groups` claims per request from our table
- [Which policies use live groups?](issues/06-live-vs-snapshot-per-policy.md): all candidates are live groups; RoundRobin/BestAvailable pick an assignee from the combined stage groups sorted by id; Specific = first matching rule's assign_to USER (a stage-group member; amended 2026-12-03)
- [Does the Approver role still gate review?](issues/07-approver-gate.md): Elsa's `user-tasks:claim`/`complete` permissions; the round-robin pick skips users without complete
- [What may supervisors and observers do?](issues/08-supervisor-observer-capabilities.md): supervisors read/assign/release/cancel, never complete; stage observers read that stage's tasks; workflow observers read all tasks + journey; carried in task Tags
- [How do they list tasks?](issues/09-supervised-task-lists.md): no separate inbox in v1; through the ticket journey
- User API guard (grilling 2026-12-02): `POST /api/users` rejects changing the caller's own roles and granting any role with `user-tasks:supervise`; Configurators otherwise manage users
- Build scope (grilling 2026-12-02): API, `.http` samples, smoke and unit tests now; the Angular UI (group pickers, group/user screens) is a follow-up effort
