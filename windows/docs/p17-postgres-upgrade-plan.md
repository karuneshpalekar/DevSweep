# Plan: guided PostgreSQL upgrade (P17)

Status: built on `windows-p17-postgres-upgrade`, CI green, not merged (decision D1, 2026-12-22: in 0.3.0).
Source: Mac `Core/Sources/DevSweepCore/Runtimes/RuntimeScanner.swift` (the `.guided` step and `PostgresUpgrade.script`),
`RuntimeProbes.swift` (`postgres()`), `App/Views/RuntimesView.swift` (the PostgreSQL panel, step cards with Copy).

## 1. What the Mac does

- When the PostgreSQL that is running (else the default one) is Homebrew's and is **end of life or ending soon**, and
  endoflife.date names a newer supported major (the newest non-ended cycle that is already released), the panel shows a
  guided step "Upgrade PostgreSQL 14 to 18" instead of the plain "switch to" step other tools get.
- The script: install the new formula, start the old server, `pg_dumpall` into `~/DevSweep Backups/<from>-<stamp>.sql`,
  count the rows of every table of every database, ask, stop old and start new, restore the dump with `psql -f`, count
  again, `diff` the counts (stop with "how to go back" when they differ), link the new version, ask before
  uninstalling the old one; the old data folder and the backup are always kept.
- Other PostgreSQL installs that are not running and not the default get a "Remove" step (data folder kept).
- Nothing runs silently: the step is shown with its commands, Copy, and a Terminal window that waits for Return.

## 2. Windows: how PostgreSQL is installed

| Installer | Folders | Service | Registry |
|---|---|---|---|
| EDB installer | `C:\Program Files\PostgreSQL\NN\{bin,data}` | `postgresql-x64-NN` (NetworkService) | `HKLM\SOFTWARE\PostgreSQL\Installations\postgresql-x64-NN` (Base Directory, Data Directory, Version, Service ID, Super User) and `...\Services\postgresql-x64-NN` (Port, Data Directory, Database Superuser) |
| winget `PostgreSQL.PostgreSQL.NN` | same (winget runs the EDB installer) | same | same, plus an Uninstall entry with the winget id |
| Chocolatey `postgresqlNN` | same (the package runs the EDB installer) | same | same |
| Scoop `postgresql`, `versions/postgresqlNN` | `~\scoop\apps\postgresql*\<ver>`, data in Scoop's `persist` | none (started with `pg_ctl`) | none |

So EDB, winget and Chocolatey share one layout and differ only in how the new major is installed and the old one
removed. Scoop has no service and no fixed port; it gets a plain note instead of the guided step (see 5).

## 3. Detection (PostgresProbe)

Already found: version, folder, data folder, running state, owner (EDB / winget / Chocolatey / Scoop). Added:
- **Service name**: `Service ID` of the Installations key, else the Services key whose Data Directory matches, else
  `postgresql-x64-NN` when that key exists.
- **Port**: `Port` of the Services key, else `port = N` in `<data>\postgresql.auto.conf` then `postgresql.conf`
  (read only, last value wins), else unknown (the steps then assume 5432 and say so).
- **Superuser**: `Super User` / `Database Superuser`, else `postgres`.

## 4. The guided step (same trigger and target as the Mac)

Shown when the running install (else the default, else the newest of your own) uses the EDB layout (EDB, winget or
Chocolatey), is end of life or ending soon, and endoflife.date's recommended major is newer. If that newer major is
already installed it is reused (no install stage; its port and service are used). The new server goes on the first
port above the old one that no other found install uses (normally 5433), then takes the old port at the switch.

Every stage is a card with its commands, a **Copy** button and warnings. There is **no Run button**: the person opens
PowerShell as administrator and pastes each stage, reading the output before the next. The CLI's `--open-step` and
`--script-step` refuse this step. All values are single-quoted literals; the password is typed into the window
(`Read-Host -AsSecureString`) and never stored.

| Mac | Windows stage |
|---|---|
| variables, backup folder, `ask`, `count_rows` | **1. Prepare this window**: `$Old`, `$OldData`, `$OldService`, `$OldPort`, `$New`, `$NewData`, `$NewService`, `$NewPort`, `$Backups` (`%USERPROFILE%\DevSweep Backups`), `$Stamp`, `PGUSER`, password, `Count-Rows` |
| start old, `pg_dumpall`, count rows | **2. Back up PostgreSQL 14**: `Start-Service` if stopped, `pg_dumpall -f`, `Count-Rows` into `.counts` |
| `brew install postgresql@18` | **3. Install PostgreSQL 18 next to it**: winget `--override` (EDB unattended, `--serverport $NewPort`, same password) for EDB and winget installs; `choco install postgresqlNN --params "/Port:... /Password:..."` for Chocolatey; then `Get-Service` and `pg_isready` on the new port. Skipped when 18 is already there |
| stop old, start new, `psql -f`, count, `diff` | **4. Restore into 18 and compare**: `psql -f` with a log, `Count-Rows` on the new port, `Compare-Object` and a plain "All tables match" or "Stop here, 14 is untouched" |
| `brew services stop/start`, link | **5. Switch**: `Stop-Service` old and set it to Manual, `ALTER SYSTEM SET port = 5432` on 18, update the Services key's Port, `Restart-Service` 18, `pg_isready` and `show server_version` on 5432. How to go back is shown |
| ask, `brew uninstall` | **6. Later, when you're sure: remove 14**: `uninstall-postgresql.exe` (EDB), `winget uninstall --id PostgreSQL.PostgreSQL.14 --exact`, or `choco uninstall postgresql14 -y`. The data folder and the backup are kept; DevSweep says where |

Why dump and restore rather than `pg_upgrade`: it is what the Mac does, it works across the EDB data folder's
NetworkService permissions without running as another account, and the row counts prove the copy. A note in stage 4
says `pg_upgrade` is faster for very large databases and points to the PostgreSQL docs, without commands.

## 5. Other cases

- Scoop install out of support: an info issue ("Scoop's PostgreSQL has no Windows service; upgrade with
  `pg_dumpall` and a restore, see ..."), no guided step.
- Unknown port: steps use 5432 and stage 1 says "DevSweep couldn't read the port; check `port` in postgresql.conf".
- Other installs that are not running and not the one being upgraded keep today's Remove step (out of support only).
- The generic "Switch to PostgreSQL 18" step is no longer offered for PostgreSQL (the guided step replaces it).

## 6. Work

1. Core: `Installation.ServiceName`, `Port`, `SuperUser`; probe reads them; `GuidedStage` record and
   `RuntimeStep.Stages`; `PostgresUpgrade.Plan(...)` builds the stages; reporter wires it as the Mac does.
2. App: a guided step card (numbered stages, Copy per stage, Copy all, warnings, no Run); `OpenFix` ignores guided
   steps. CLI prints the stages and refuses to open or script them.
3. Sample data: PostgreSQL 14 running (EDB, port 5432) ending soon, the guided step built by `PostgresUpgrade.Plan`;
   tour shots of the panel in light, dark and high contrast, scrolled through the stages.
4. Tests: probe reads service, port and superuser from fake registry keys and conf files; plan for EDB, winget,
   Chocolatey, target already installed, port collision, unknown port; reporter trigger (only when out of support,
   not for Scoop); no Run for guided steps (view model); CLI refusal.
5. Docs: parity checklist row, `release-notes/NEXT.md`, `p17-postgres-upgrade.md`.
