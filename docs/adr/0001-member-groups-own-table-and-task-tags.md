# 0001: Member groups live in our table; observer and supervisor groups ride on task tags

Status: accepted (2026-12-02); its supervisor and observer group lists are replaced by ADR 0002 (monitor_groups + roles).

## Context

Configurations must name groups of people (per stage: reviewers and observers; per workflow: supervisors and observers)
instead of individual users (the one user reference left is a Specific rule's `assign_to`, which picks one reviewer of the stage), with membership that changes without republishing. Elsa 3.10 user tasks support group
candidates natively (`CandidateGroups`, `MembershipResolutionMode.Live`, actor groups from `groups` claims) and a per-task
authorization seam (`IUserTaskAccessPolicy.AuthorizeAsync`). Elsa Identity has users and roles, but no groups.

## Decision

- Groups and their members are stored in our `Application` schema (`MemberGroups`, `MemberGroupUsers`), with a
  server-generated id and soft delete. Members are Elsa users. Elsa roles stay permissions only.
- An `IClaimsTransformation` adds a `groups` claim per non-deleted group of the signed-in user, so Elsa's own matching
  (`UserTaskActor.Groups`) works for live stage groups.
- Stage groups become Elsa `CandidateGroups` (Live). RoundRobin and BestAvailable expand the combined stage groups to users
  only to pick the assignee. Specific: the first matching rule assigns the task to its `assign_to` user, who must be a
  member of the stage groups (changed 2026-12-03: an earlier version gave the task to a rule-chosen group).
- Stage/workflow observer groups and workflow supervisor groups are written into each task's `Tags` at creation. One
  scoped decorator around Elsa's sealed `DefaultUserTaskAccessPolicy` grants read (observers) and read/assign/release/cancel
  (supervisors) by comparing `task.Tags` with the actor's groups. The decorator never hands out a manager query scope.

## Alternatives rejected

- **Elsa roles as groups**: a role is a permission set, so joining a group would grant permissions; Elsa cannot query
  users by role (it loads every user).
- **Looking up the configuration on every authorization**: `AuthorizeAsync` runs about 8 times per listed task, so it would
  need a cache. Tags are already on the task, and a published version never changes.
- **Copying group members into the configuration**: freezes membership into the version, which defeats the point of a group.

## Consequences

- Removing someone from a group revokes their live access immediately (claims are rebuilt on every request).
- Changing a published version's observer or supervisor groups needs a new version, just like any other configuration change.
- The configuration contract changes (stage `members` and top-level `supervisors` are removed): the dev database must be
  reset (CODING_STANDARDS.md).
