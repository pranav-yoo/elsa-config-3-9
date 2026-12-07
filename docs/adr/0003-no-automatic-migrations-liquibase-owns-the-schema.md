# 0003: No automatic migrations; Liquibase owns the schema

Status: accepted (2026-12-07).

## Context

The company does not allow automatic migrations, and the app's database user may only read and write rows (SELECT,
INSERT, UPDATE, DELETE), not change the schema. The app used to change it at startup three ways: `MigrateAsync()` for our
`ApplicationDbContext`, Elsa's EF features (`RunMigrations` defaults to true) for Elsa's tables, and `CREATE DATABASE` in
Development. Schema changes run in a Liquibase stage as the schema owner.

## Decision

- The app runs no DDL anywhere, Development included: no `MigrateAsync`, `RunMigrations = false` on Elsa's Identity,
  Management, Runtime and UserTasks features, no `CREATE DATABASE`.
- `changelogs/` holds a Liquibase changelog for every table, Elsa's and ours: one formatted-SQL changeset per EF
  migration, generated from the EF migrations (which stay as the source of the SQL and are never run). Each changeset
  keeps EF's `__EFMigrationsHistory` insert.
- At startup the app checks, read-only, that every migration it was built with is in `__EFMigrationsHistory`, and stops
  with the missing names otherwise.
- Grants for the app user are the DBA's, not in the changelog. Databases migrated by the old startup code are adopted
  with `liquibase changelog-sync`.

## Consequences

- A new EF migration, or an Elsa upgrade that brings one, needs its changeset added to `changelogs/` (see its README);
  forgetting it stops the app at startup instead of failing on the first request.
- Local development needs one Liquibase run (Docker) before the first start and after pulling a new changeset.
- Rejected: an EF migration bundle (automatic, and hides the SQL from review); checking Liquibase's own
  `DATABASECHANGELOG` (couples the app to Liquibase internals and ships the changelog with it); dropping the check.
