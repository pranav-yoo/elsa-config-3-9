# Research: Elsa live group candidates, end to end

Answers `.scratch/member-groups/issues/01-elsa-live-group-candidates.md`.

**Sources (all primary, Elsa 3.10.3 as shipped in this repo):**
- `Elsa.UserTasks.dll` and `Elsa.UserTasks.Persistence.EFCore.dll` from `ilworkflow.API/bin/Debug/net10.0/`,
  decompiled with `ilspycmd` 11.2. Code quoted below is decompiled, so names of locals are ILSpy's.
- `Elsa.Identity.dll` (same folder), decompiled, for the token claims.
- `~/.nuget/packages/elsa.usertasks/3.10.3/lib/net10.0/Elsa.UserTasks.xml` (thin; mostly confirms intent).
- The Elsa GitHub source was not consulted; the shipped binary is the authority for the version we run.

Everything is **observed** in decompiled code unless marked **(inferred)**.

## 0. Up-front gotcha: groups go in `CandidateGroups`, not `CandidateUsers`

`Elsa.UserTasks.Activities.UserTask` has three separate inputs: `Assignee`, `CandidateUsers`, `CandidateGroups`
(plus `ExcludedUsers`, `MembershipResolutionMode`). `MembershipResolutionMode` **defaults to `Live`**
(`UserTaskMembershipResolutionMode { Live = 0, Snapshot = 1 }`). `TicketReview.cs` sets only `CandidateUsers`
and `Assignee` and forces `Snapshot`.

In Live mode, `DefaultUserTaskAccessPolicy.IsCandidate` checks `CandidateUsers` against `actor.Subject` and
`CandidateGroups` against `actor.Groups`. A Group reference put into `CandidateUsers` would never match a user subject
in memory. (Inferred: the EF repository persists candidates by the reference's own `ParticipantType` and, on load,
splits them back into `CandidateUsers`/`CandidateGroups` by type, so it would "heal" after a reload. Do not rely on
that; use `CandidateGroups`.)

## 1. How Elsa matches the actor

`DefaultClaimsIdentityResolver.ResolveAsync(ClaimsPrincipal)` (implements `IUserTaskIdentityResolver`):

- Subject id: claim `UserTasksOptions.SubjectClaimType` (default `"sub"`), falling back to `ClaimTypes.NameIdentifier`.
  No subject means no actor (`null`).
- Tenant: claim `TenantClaimType` (default `"tenant"`) else `DefaultTenantId` (default `""`).
- Provider: claim `ProviderClaimType` (default `"elsa:identity-provider"`) else `DefaultProvider` (default `"default"`).
- Display name: claim `DisplayNameClaimType` (default `"name"`) else `principal.Identity.Name`.
- **Groups**: every claim of any type in `UserTasksOptions.GroupClaimTypes` (default **`["groups", "group"]`**),
  non-blank, distinct (ordinal), each becomes
  `new ParticipantReference(tenantId, provider, UserTaskParticipantType.Group, claimValue)` with **no display name**,
  and **the same tenant and provider as the user**. These are `UserTaskActor.Groups`.
- Permissions: claims of `PermissionClaimTypes` (default `["permission", "permissions"]`), value `"none"` ignored.
- `IsManager` = role `user-tasks:manager` or permission `user-tasks:supervise`.

Matching is `ParticipantReference.Matches`: ordinal equality of **TenantId, Provider, Type and Id**;
`DisplayName` is ignored.

So for a group candidate to match, it must be
`new ParticipantReference("", "default", UserTaskParticipantType.Group, "<exact claim value>")` in this app
(same `""` tenant and `"default"` provider that `TicketState.User` and `AssignmentLoad` already use), and the claim
value is compared case-sensitively.

In SQL (`EFCoreUserTaskRepository`, Available scope) groups are matched by
`UserTaskCandidates.ParticipantKey == "{Provider}|{Type}|{Id}"`, e.g. `default|Group|finance`, plus the row's
`TenantId`; the scope is denied outright (`Where(_ => false)`) if any actor group has a different tenant.

**This app has no group claims today**: `Elsa.Identity`'s `DefaultElsaTokenService` issues `sub`, `name`, roles,
tenant and session claims, no `groups`. So `UserTaskActor.Groups` is always empty here. To use Live groups we must
put group ids into the principal (inferred options: add `groups` claims when the token is issued, an
`IClaimsTransformation` that reads our group membership per request, or replace `IUserTaskIdentityResolver`).
A per-request lookup is what makes membership truly "live"; claims baked into a token are only as fresh as the token.

## 2. Query scopes for a group member

`DefaultUserTaskAccessPolicy.CreateScopeAsync` requires permission `user-tasks:view`, rejects guests, and only
managers may use `All` / `NeedsAttention`. It builds `UserTaskQueryScope(tenant, actor.Subject, actor.Groups, ...)`,
with `ExcludeBlocking = !isManager` (tasks with `HealthSeverity == Blocking` are hidden from non-managers).

`EFCoreUserTaskRepository` filters per kind:

| Scope | Predicate | Group member sees the Live group task? |
|---|---|---|
| `Assigned` | `AssigneeProvider/Type/Id == subject` | Only after claiming (or being assigned). Groups not used. |
| `Available` | `AssigneeId == null`, not terminal (status not 6/7/8), subject not in `UserTaskExclusions`, and: Live → a `UserTaskCandidates` row with type User matching subject **or** type Group whose `ParticipantKey` is in the actor's group keys; Snapshot → a `UserTaskSnapshotMembers` user row matching subject | **Yes**, while unassigned. |
| `History` | terminal (Completed/TimedOut/Cancelled) **and** a `UserTaskEvents` row whose actor is the subject | Only if they acted on it (claim, release, complete...). Group membership alone gives no history. |

The list item (`UserTaskModelMapper.ToSummaryAsync`) shows `CandidateSummary` as a count only, e.g. `"2 users, 1 group"`
(Live counts `CandidateUsers`/`CandidateGroups`; Snapshot counts snapshot users/`SnapshotGroups`). Candidate
identities, groups included, are not disclosed to non-managers. `AllowedActions` is computed per item from the policy.

## 3. Can a group member claim / complete?

`DefaultUserTaskAccessPolicy.AuthorizeAsync` (after tenant check, required permission, guest and blocking checks):

- `ReadSummary`: manager, assignee, **candidate**, completer, or any event actor → group member yes.
- `ReadProtected` (task data, instructions): manager, or assignee (completer if terminal) → group member **no** until claimed.
- `Claim` (needs `user-tasks:claim`): not terminal, `Status` is `Unassigned` or `Available`, **`IsCandidate`**, not
  excluded. In Live mode `IsCandidate` = not in `ExcludedUsers`, and (`CandidateUsers` matches subject **or**
  any `CandidateGroups` entry matches any `actor.Groups` entry). → **group member can claim** an unassigned task.
- `ClaimAsync` then sets `Assignee = actor.Subject` (with the display name from the token's `name` claim),
  `AssignedAt`, `Status = Assigned`, and records a `Claim` event with the actor.
- `Complete` (needs `user-tasks:complete`): **assignee only** (manager is not enough). So a group member completes
  after claiming.
- `Release` (needs `user-tasks:claim`): not terminal and actor is the assignee.
- `Assign`, `Cancel`, `UpdateScheduling`, `Manage`, `IssueInvitation`, `RetryResolution`: manager only.

Membership is evaluated **at request time from the actor's current claims**, against the group references stored on
the task. Removing someone from a group (and refreshing their claims) removes their Available/Claim rights at once;
it does **not** un-assign a task they already claimed (assignee check is by subject).

## 4. Display name of a group participant

- **Elsa never calls `IUserTaskParticipantDirectory.ResolveDisplayNamesAsync`** itself in 3.10.3: no call sites in
  `Elsa.UserTasks.dll` or the EF assembly. It is a host helper; this repo calls it in `TicketReview.ResolveNamesAsync`
  and `TasksController` (assign).
- The stored name is whatever `ParticipantReference.DisplayName` the activity input carried:
  `UserTaskCandidates.DisplayName` column (written by `ToCandidate`). Group refs built by the claims resolver carry
  no name (but those are never stored; only the candidate refs from the activity are).
- `IdentityParticipantDirectory.ResolveDisplayNamesAsync` passes Group references through unchanged, so a group
  candidate would be stored with `DisplayName = null` unless we set it when building the reference.
- Where it would show: `UserTaskParticipantSummary.From` maps a Group to `Kind = "group"` with `DisplayName`, but
  candidates are not projected to non-managers anyway (only the count). (Inferred: group names only matter for
  manager/detail views or our own UI; the summary list shows `"1 group"`.)
- `SearchAsync` is used by `ListParticipantsEndpoint` (participant picker), which can return groups by type.

## 5. When Elsa calls `EnumerateGroupMembersAsync`, and what it stores

Only in **Snapshot** mode, in two places of `DefaultUserTaskManager`:

1. `ProjectAsync` (task creation from the bookmark): if `MembershipResolutionMode == Snapshot`, it adds
   `CandidateUsers` to `snapshotMembers`, `CandidateGroups` to `snapshotGroups`, and for each candidate group appends
   `await participantDirectory.EnumerateGroupMembersAsync(group)` to `snapshotMembers`. An exception sets
   `HealthSeverity = Blocking`, `HealthCode = "snapshot-resolution-failed"`; no directory registered with groups present
   gives `"snapshot-directory-missing"` (Blocking). Blocking tasks are hidden from non-managers' lists and refused for
   all non-manager operations.
2. `RetryResolutionAsync` (manager only): same enumeration again for Snapshot tasks with groups, replacing
   `SnapshotMembers`/`SnapshotGroups`.

**Live mode never enumerates.** Note our `IdentityParticipantDirectory.EnumerateGroupMembersAsync` returns empty, so a
Snapshot task with groups today would snapshot zero members from them (not Blocking, just nobody).

Storage (EF, PostgreSQL):
- `UserTaskCandidates` table: one row per `CandidateUsers` (`Source = DirectUser`) and `CandidateGroups`
  (`Source = DirectGroup`) entry, with `ParticipantKey`, `ParticipantType`, `ParticipantId`, `Provider`, `DisplayName`.
  Written in both modes.
- `UserTaskSnapshotMembers` table: one row per `SnapshotMembers` (the users, incl. enumerated members) and per
  `SnapshotGroups` (the groups themselves, type Group). No display name column; `SourceGroupProvider`/`SourceGroupId`
  exist but `ToSnapshot` does **not** fill them (so you cannot tell which group a member came from).
- In Snapshot mode, Available/Claim use only `UserTaskSnapshotMembers` user rows; `CandidateGroups` are not matched
  against `actor.Groups` at all.
- (Inferred risk) `SnapshotMembers.Distinct()` uses record equality, which includes `DisplayName`; the same user with
  and without a name (direct candidate plus enumerated member) would make two rows and could hit the unique index
  `(TenantId, TaskId, Provider, ParticipantType, ParticipantId)`. Return enumerated members with the same display
  name as direct candidates, or without, consistently.

## 6. Live groups together with a direct assignee (round robin); Release

- Creation: `Status = Assignee != null ? Assigned : (has candidates ? Available : Unassigned)`. With round robin's
  `Assignee` set, the task is **Assigned** from the start.
- While assigned: the assignee sees it in `Assigned` and can complete. Group members (and other candidate users) do
  **not** see it in `Available` (`AssigneeId == null` is required) and **cannot claim** (`Claim` needs status
  Unassigned/Available). They can still read its summary by id (`ReadSummary` includes candidates).
  There is no "steal"; only a manager can `Assign` it elsewhere (`AssignAsync` does not check the new assignee is a
  candidate, only tenant and exclusions).
- `ReleaseAsync` (by the assignee): `Assignee = null`, `AssignedAt = null`,
  `Status = HasCandidates(task) ? Available : Unassigned`, where `HasCandidates` = any `CandidateUsers`,
  `CandidateGroups` or `SnapshotMembers`. With Live groups the task returns to **Available** and every current group
  member (plus candidate users) can see and claim it. So Live groups coexist fine with round robin: round robin picks
  the first owner, the group is the fallback pool on release.
- The candidate set never changes on claim/assign/release; group membership is re-read from claims on every request.

## Summary for the map

Elsa 3.10.3 supports Live group candidates fully, but only if (a) we pass groups in `UserTask.CandidateGroups` as
`ParticipantReference("", "default", Group, id)`, (b) the principal carries `groups`/`group` claims with those ids
(Elsa Identity does not emit them; this is the custom gap), and (c) we switch `MembershipResolutionMode` to `Live`
(or implement `EnumerateGroupMembersAsync` for Snapshot). Group names are ours to set on the reference; Elsa shows only
counts to non-managers.
