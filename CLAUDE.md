# Agent notes

- **Domain terms**: `GLOSSARY.md`. **Which class runs at each ticket stage**: `docs/stages/README.md`.
- **Elsa API questions** (types, members, behaviour): read the package XML docs first, `~/.nuget/packages/elsa.<module>/3.10.3/lib/net10.0/*.xml`.
- **Verify**: `dotnet build ilworkflow.slnx --no-incremental` and `dotnet test ilworkflow.UnitTests`; then, with the API
  running in Development (`ElsaApi:Enabled`) and the Authentication.http users created, `dotnet test ilworkflow.Tests` (every `.http` sample).
- **Running the API** needs PostgreSQL up (cloud containers: `service postgresql start`), the settings from `Setup.ps1`, and the
  schema from `changelogs/` (no Docker here: run its files with `psql -1 -f` in master order). The app never runs DDL.
- **Schema changes**: add a changeset to `changelogs/` (see its README); the app only checks at startup that it was applied.
- **Breaking stored data**: a change to a persisted shape needs a reset or migration plan, see `CODING_STANDARDS.md`.
