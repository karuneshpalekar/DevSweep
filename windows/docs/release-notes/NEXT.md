# DevSweep for Windows: next release (draft)

Draft notes for the next Windows release. Each milestone adds its own section; rename to `<version>.md` when releasing.

## What AI coding tools leave behind (P15)

- **Antigravity conversations for projects you deleted.** Antigravity 2 keeps every agent conversation (its transcript,
  plans and notes) after the project's folder is gone. DevSweep lists them by project, with how many conversations each
  has and when you last used it, and also removes the project from Antigravity's list. Projects you still have but
  haven't worked on in 90 days are listed too, unticked until you choose them in Review. Each project is one choice in
  Review that covers all its conversations' files. Conversations on remote machines, or not tied to any folder, are
  never touched. DevSweep reads Antigravity's conversation list from a copy, so the app's own database is never opened.
  Antigravity has to be quit first.
- **Claude Code chat history for projects you deleted.** Claude Code keeps every session after its project's folder is
  gone. DevSweep lists them by project, with how many sessions each has. Projects you still have but haven't used Claude
  Code on in 90 days are listed too, unticked. Only session files are offered, and only when the folder recorded inside
  a session matches where it is saved: Claude Code's memory for a project and your settings are never touched, and
  DevSweep refuses to remove anything else in `%USERPROFILE%\.claude\projects` whatever a rule says. A project used in
  the last day, or on a drive that isn't connected, is left alone.
- **Agent worktrees.** The extra copies of a project Claude Code makes in `.claude\worktrees` are listed once they've sat
  for two weeks, and only if removing them loses nothing: a worktree with uncommitted files, untracked files, commits
  that aren't on a remote, or that git has locked is left out, and DevSweep checks again with git right before removing
  one.
- **The Claude app's virtual machine** is shown with its size when it's over 2 GB, so you know where the space went.
  DevSweep never removes it; the only action is Show in File Explorer.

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
