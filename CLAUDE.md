# Agent notes

- **Domain terms**: `GLOSSARY.md`. **Which class runs at each ticket stage**: `docs/stages/README.md`.
- **Elsa API questions** (types, members, behaviour): read the package XML docs first, `~/.nuget/packages/elsa.<module>/3.10.3/lib/net10.0/*.xml`.
- **Verify**: `dotnet build ILWorkFlow.slnx --no-incremental` and `dotnet test ILWorkFlow.UnitTests`; then, with the API
  running in Development (`ElsaApi:Enabled`) and the Authentication.http users created, `dotnet test ILWorkFlow.Tests` (every `.http` sample).
- **Running the API** needs PostgreSQL up (cloud containers: `service postgresql start`), the settings from `Setup.ps1`,
  and our tables created from `changelog-files/*.sql`, run in file-number order (the API does not migrate them).
- **Changing a table**: append a new changeset to its file in `changelog-files/`; never edit a changeset that has already run.
- **Breaking stored data**: a change to a persisted shape needs a reset or migration plan, see `CODING_STANDARDS.md`.

## Agent skills

### Issue tracker

GitHub Issues on `pranav-yoo/elsa-config-3-9`. See `docs/agents/issue-tracker.md`.

### Triage labels

The five default role labels (`needs-triage`, `needs-info`, `ready-for-agent`, `ready-for-human`, `wontfix`). See `docs/agents/triage-labels.md`.

### Domain docs

Single-context: root `GLOSSARY.md` and `docs/adr/`. See `docs/agents/domain.md`.
