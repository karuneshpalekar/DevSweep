# Next release

## Guided PostgreSQL upgrade (P17)

- Health shows a guided upgrade in the PostgreSQL panel when the PostgreSQL you run (from the EDB installer, winget or
  Chocolatey) is out of support or close to it, as the Mac app does. It upgrades to the newest supported major in six
  stages: prepare the window, back up everything with pg_dumpall and count the rows of every table, install the new
  major next to the old one on another port, restore the backup and compare the row counts, switch services and ports,
  and later remove the old version. The old data folder and the backup are always kept.
- Each stage has its commands, a Copy button and what to check before going on. DevSweep never runs them: you paste
  them into PowerShell opened as administrator. The password is typed into that window and never saved.
- DevSweep now reads each PostgreSQL server's Windows service, port and superuser (from the installer's registry
  records, else the data folder's configuration).
- Scoop's PostgreSQL (no Windows service) gets a short note on how to upgrade instead.
- `devsweep runtimes` prints the stages and refuses to open or script a guided step.
