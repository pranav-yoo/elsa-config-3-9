# 0002: One role per user decides what; the workflow's groups decide where

Status: accepted (2026-12-04). Replaces ADR 0001's supervisor and observer group lists.

## Context

Workflow-specific supervisors and monitors were configured as separate group lists (`supervisor_groups`, `observer_groups`,
stage `observer_groups`), each granting fixed rights. We want Elsa's own roles and permissions to decide *what* someone
may do, but Elsa roles are global: Elsa's `user-tasks:supervise` makes a user a manager of every workflow in the tenant.

## Decision

- Three roles, exactly one per user (since 2026-12-20; earlier five: Requester, Viewer and Agent merged into Actor):
  Actor (raise, claim, complete), Supervisor (Actor's + assign, cancel, update), Configurator (`*`, almost admin). Roles stay
  editable through `/api/v1/roles`; the code checks permissions, never role names.
- A workflow names groups for scope: stage `groups`, `monitor_groups` (watch the workflow) and `requester_groups` (raise
  tickets). A monitor may do on that workflow's tasks what their role's `user-tasks:*` permissions allow (view, assign,
  cancel, update), through the same `TaskAccessPolicy` wrapper around Elsa's sealed policy; never complete.
- No role gets `user-tasks:supervise` except the Configurator, so supervision stays per workflow.

## Alternatives rejected

- **One role per workflow** ("Supervisor-expense"): roles multiply with every workflow, and one role per user forbids it.
- **Group lists that carry the rights** (ADR 0001's supervisor/observer lists): two places define what someone may do.
- **Elsa's `supervise` for supervisors**: opens every workflow.

## Consequences

- The configuration contract changes again (three lists become `monitor_groups` + `requester_groups`): reset the dev database.
- The earlier user/role safety rules are gone: every Configurator is an administrator by design.
