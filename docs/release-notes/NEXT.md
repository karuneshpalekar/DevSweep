Draft notes for the next Mac release. Rename to <version>.md when releasing.

## What changed on the Mac

- **Antigravity conversations for projects you deleted.** Antigravity 2 keeps every agent conversation (its transcript, plans and notes) after the project's folder is gone. DevSweep now lists them by project, with how many conversations each has and when you last used it, and also removes the project from Antigravity's list. Projects you still have but haven't worked on in 90 days are listed too, unticked until you choose them in Review. Conversations on remote machines, or not tied to any folder, are never touched. Antigravity has to be quit first.
- **Claude Code chat history for projects you deleted.** Claude Code keeps every session after its project's folder is gone. DevSweep lists them by project, with how many sessions each has. Projects you still have but haven't used Claude Code on in 90 days are listed too, unticked. Only session files are offered: Claude Code's memory for a project and your settings are never touched.
- **Agent worktrees.** The extra copies of a project Claude Code makes in `.claude/worktrees` are listed once they've sat for two weeks, and only if removing them loses nothing: a worktree with uncommitted files, untracked files or commits that aren't on a remote is left out, and DevSweep checks again right before removing one.
- **The Claude app's virtual machine** is shown with its size when it's over 2 GB, so you know where the space went. DevSweep doesn't remove it.
