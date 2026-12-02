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

- UI: group pickers in configuration, observer/supervisor inboxes, group management screen.
- Migration of existing configurations (`members`, `supervisors`) once the contract shape is decided.

## Out of scope

- Changing Elsa's global supervisor / manager role.
- Nested groups (a group containing groups).
