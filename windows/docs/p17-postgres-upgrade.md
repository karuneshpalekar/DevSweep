# P17: guided PostgreSQL upgrade (summary)

Branch `windows-p17-postgres-upgrade`, plan in `p17-postgres-upgrade-plan.md`. Not merged.

## What it does

When the PostgreSQL that is running (else the one a new terminal runs) comes from the EDB installer, winget
(`PostgreSQL.PostgreSQL.NN`) or Chocolatey (`postgresqlNN`), is end of life or ending soon, and endoflife.date names a
newer supported major, Health's PostgreSQL panel shows **Upgrade PostgreSQL 14 to 18** (the Mac's trigger and target).
It replaces the generic "Switch to" step for PostgreSQL. Stages, each with its commands, a Copy button and what to check:

1. **Prepare this window**: names both servers (`$Old`, `$OldService`, `$OldPort`, `$New`, `$NewService`, `$NewPort`),
   asks for the database password with `Read-Host -AsSecureString` (never saved), makes `%USERPROFILE%\DevSweep Backups`,
   defines `Get-RowCounts`, checks the window is elevated.
2. **Back up**: starts the old service if needed, `pg_dumpall -f`, counts the rows of every table.
3. **Install the new major next to it** on the first port above the old one that no other install uses (5433):
   `winget install --id PostgreSQL.PostgreSQL.18 --exact --interactive` (EDB and winget installs) or
   `choco install postgresql18 --params "/Port:... /Password:..."`; then `Get-Service` and `pg_isready`.
   If 18 is already installed it is reused on its own port ("Start PostgreSQL 18").
4. **Restore and compare**: `psql -f` with a log, counts again, compares; "Stop here, 14 is untouched" on a mismatch.
5. **Switch**: stops the old service and sets it to Manual, `ALTER SYSTEM SET port = <old port>` on the new server,
   updates the EDB registry record's Port, restarts, `pg_isready` and `show server_version`. How to go back is shown.
6. **Later, when you're sure: remove the old version** with its own tool (`uninstall-postgresql.exe`,
   `winget uninstall`, `choco uninstall`). The old data folder and the backup are kept.

There is no Run button: the person pastes each stage into PowerShell opened as administrator. `OpenFix` ignores guided
steps, `TerminalScript.Build` refuses them, and `devsweep runtimes` prints the stages and refuses `--open-step` /
`--script-step` for them. Dump and restore (as on the Mac) rather than `pg_upgrade`, because it works with the EDB
data folder's NetworkService permissions and the row counts prove the copy; stage 4 mentions `pg_upgrade` for very
large databases.

Detection: the probe now reads each server's service name, port and superuser from
`HKLM\SOFTWARE\PostgreSQL\Installations\*` (Service ID, Super User) and `...\Services\*` (Port, Data Directory,
Database Superuser), else the port from `postgresql.auto.conf` / `postgresql.conf`. An unknown port is assumed 5432
and stage 1 says so. Scoop's PostgreSQL (no service) gets an info note instead of the guided step.

## Verified

- CI run 51021416967 on `78c35bb`: all 4 jobs green (Core tests 564 passed).
- Tests (`PostgresUpgradeTests`, 11 tests, 18 cases): registry and conf detection, port parsing, trigger and target, stage
  order (dump before restore before compare before switch before removal), EDB / winget / Chocolatey commands, target
  already installed, port collision, unknown port, quoting, Scoop note, no double removal, no script for guided steps;
  view model test: the sample's guided step has 6 stages and is never opened.
- Screenshots looked at (light, dark, high contrast): `health-tools-postgres`, `-stages`, `-stages-2`, `-stages-3`.
  UI Automation checks: Copy for stage 1 and 6 and Copy all reachable, no "Open ... in PowerShell" for the guided step.

## Not verified

- The commands have not been run against a real PostgreSQL on a PC (no Windows machine here). In particular the
  EDB installer's choice of port in the interactive wizard, Chocolatey's `/Port` and `/Password` parameters, and the
  restore of a large database.
- A password containing a double quote or spaces breaks the Chocolatey `--params` line (the stage says to check).

## Also in this branch

- `YamlDotNet` 16.3.0 → 18.1.2 (NuGet audit GHSA-r5w3-c3gf-w53h failed restore), the same one-line change P14, P15
  and P18 made.
