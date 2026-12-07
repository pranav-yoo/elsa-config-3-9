# Database changelogs (Liquibase)

The app never changes the schema: it has no automatic migrations and its database user may only read and write rows
(SELECT, INSERT, UPDATE, DELETE). All DDL runs from this folder in the Liquibase stage, as the schema owner. Grants for the
app user are the DBA's job and are not in these files.

```
db.changelog-master.yaml              explicit include order: Elsa's contexts first, then ours
elsa/<context>/<ElsaMigrationId>.sql   Elsa's own migrations (identity, management, runtime, usertasks)
ilworkflow/NNN_<description>.sql       our migrations (ApplicationDbContext, schema `application`, snake_case names)
```

Each file is one changeset in Liquibase formatted SQL (`--changeset ilworkflow:<id> splitStatements:false`: EF's
`DO $EF$ ... $EF$` blocks contain semicolons, so the file runs as one statement). Each changeset also inserts its row into
EF's `__EFMigrationsHistory`. **Keep those inserts**: at startup the app compares that table with the migrations it was
built with and refuses to start if one is missing (read-only, it never applies anything).

## Run it

```bash
liquibase update --changelog-file=db.changelog-master.yaml \
  --url=jdbc:postgresql://<host>:5432/ilworkflow --username=<schema owner> --password=<...>
```

**Local development** (as `postgres`; the app no longer creates the database):

```bash
createdb -U postgres ilworkflow
docker run --rm -v "$PWD/changelogs:/liquibase/changelog" liquibase/liquibase:4.29.2 \
  --changelog-file=db.changelog-master.yaml --search-path=/liquibase/changelog \
  --url=jdbc:postgresql://host.docker.internal:5432/ilworkflow --username=postgres --password=<...> update
```

`host.docker.internal` reaches PostgreSQL on your machine from Docker Desktop (Windows, Mac). On Linux add
`--add-host=host.docker.internal:host-gateway`, or use `--network host` with `localhost`.

Without Docker, the files are plain SQL: run them with `psql -1 -f` (one transaction per file, as Liquibase does) in the order of `db.changelog-master.yaml` (each file is
safe to run once; Liquibase is what remembers which ran).

**A database that the old app already migrated at startup**: mark everything as applied without running it, once:
`liquibase changelog-sync --changelog-file=db.changelog-master.yaml ...` (its `__EFMigrationsHistory` rows are already there).

## Add a changeset

The EF migration classes stay the source of the SQL; nothing runs them. To get a new migration's SQL (ours, or Elsa's after
an Elsa upgrade), temporarily, without committing either:

```bash
dotnet tool install --global dotnet-ef
dotnet add ilworkflow.API package Microsoft.EntityFrameworkCore.Design --version <EF Core version>
cd ilworkflow.API   # with ConnectionStrings:Elsa and Identity:Tokens:SigningKey set (no connection is made)
dotnet ef migrations script --no-transactions --context ApplicationDbContext      # or IdentityElsaDbContext,
                                                                                  # ManagementElsaDbContext, RuntimeElsaDbContext, UserTasksElsaDbContext
```

That prints every migration of the context; copy the part after the previous migration's `__EFMigrationsHistory` insert
into a new file (keeping a schema/history-table preamble is harmless: it uses IF NOT EXISTS), add the three header lines,
and append it to `db.changelog-master.yaml`. Then revert the package reference.

- Ours: `ilworkflow/003_<description>.sql`, `--changeset ilworkflow:003_<description> splitStatements:false`.
- Elsa's: `elsa/<context>/<ElsaMigrationId>.sql`, `--changeset ilworkflow:<ElsaMigrationId> splitStatements:false`.

Never edit a file Liquibase has already run anywhere: add a new changeset instead (Liquibase checks each file's checksum).
Elsa's Labels, Alterations and Tenants contexts are not here because we do not use those modules.
