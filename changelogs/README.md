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

The SQL comes from EF migration classes; nothing runs them. Elsa's classes ship inside the Elsa NuGet packages, ours are in
`ilworkflow.Infrastructure/Persistence/Migrations`. The files in `elsa/` were generated once from Elsa 3.10.3 and are
committed like any other file; nothing regenerates them at build or startup.

Tooling (temporary, never committed; `dotnet add` also edits `Directory.Packages.props`):

```bash
dotnet tool install --global dotnet-ef
dotnet add ilworkflow.API package Microsoft.EntityFrameworkCore.Design --version <EF Core version>
cd ilworkflow.API   # with ConnectionStrings:Elsa and Identity:Tokens:SigningKey set (no connection is made)
# ... commands below ...
git checkout ../Directory.Packages.props ilworkflow.API.csproj
```

### After an Elsa upgrade

1. Bump the Elsa version in `Directory.Packages.props` and build.
2. Start the app against a database at the old version: the startup check fails and lists every new Elsa migration
   (`RuntimeElsaDbContext: 20270101000000_V3_11, ...`). That list is exactly what needs a changeset.
3. For each context in that list, script from the last migration already in `elsa/<context>/` (one file per new
   migration):

   ```bash
   dotnet ef migrations script <last file name> <new migration id> --context RuntimeElsaDbContext --no-transactions
   ```

4. Save each output as `elsa/<context>/<new migration id>.sql` with the header lines (copy them from any file there), append
   it to `db.changelog-master.yaml` after that context's last Elsa file, and run Liquibase.

Read the new SQL before it ships: a new Elsa migration can rewrite a big table (for example a new non-null column with a
default), which your DBA may want to schedule.

### Ours

Add a migration class in `Persistence/Migrations` (12-digit id, so `dotnet ef ... <from>` cannot find ours by id), then:

```bash
dotnet ef migrations script --no-transactions --context ApplicationDbContext
```

That prints every migration of our context; copy the part after the previous migration's `__EFMigrationsHistory` insert
into `ilworkflow/NNN_<description>.sql` (`--changeset ilworkflow:NNN_<description> splitStatements:false`) and append
it to `db.changelog-master.yaml`. Name new tables and columns in snake_case with `ToTable`/`HasColumnName` in
`ApplicationDbContext`.

Never edit a file Liquibase has already run anywhere: add a new changeset instead (Liquibase checks each file's checksum).
Elsa's Labels, Alterations and Tenants contexts are not here because we do not use those modules.
