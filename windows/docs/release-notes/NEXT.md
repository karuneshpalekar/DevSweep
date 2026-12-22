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
