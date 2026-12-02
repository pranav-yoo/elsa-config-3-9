---
labels: [wayfinder:research]
status: closed
assignee:
blocked-by: []
---
# How do Elsa live group candidates behave end to end?

## Question

With a task whose candidates include a Group participant and MembershipResolutionMode Live: how does Elsa match the actor (GroupClaimTypes -> UserTaskActor.Groups), what do Available/Assigned scopes return, can a group member claim, what display name does a group get, and when does Elsa call EnumerateGroupMembersAsync (Snapshot only?). Does Live mode still work with an assignee (round robin) or only as a pool?

## Resolution

Findings: [research/01-elsa-live-group-candidates.md](../research/01-elsa-live-group-candidates.md) (decompiled Elsa 3.10.3).
Live group candidates are native: put `("", "default", Group, <key>)` in `CandidateGroups` with `MembershipResolutionMode.Live`;
Elsa matches the actor's `groups`/`group` claims on every request (exact, case-sensitive). Gaps: Elsa Identity issues no
group claims (actor.Groups is empty today); group display names are ours to set; Snapshot mode is the only one that calls
`EnumerateGroupMembersAsync`. Round robin + Live group works (Assigned first, back to the group pool on release). Claim
still requires the `user-tasks:claim` permission; Assign/Cancel are manager-only by default.
