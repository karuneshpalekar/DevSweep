# P15: what AI coding tools leave behind (done)

Plan: [p15-agent-data-plan.md](p15-agent-data-plan.md). Mac source: commits `3f47a67` (Antigravity 2 conversations for
deleted/idle projects) and `edc3959` (Claude Code history, agent worktrees, Claude VM notice).
Branch `windows-p15-agent-data` (not merged into `main`).

## What changed

**Engine: a Review part can cover several files.**
- `FindingPart.Also` (optional) lists the part's other files; `AllPaths` is the main path plus those, `Covers(path)`
  ignores case. A detector puts every file of every part in `Candidate.Paths`.
- `FindingParts.Measured` sizes a part as its main path plus the `Also` paths still in the scan, and drops `Also` paths
  claimed by an earlier rule.
- `PlannedAction.ChosenPaths` expands the ticked parts to all their files. A selected path that isn't a part's main path
  is refused as foreign. History names each moved file after its part.
- Parts without `Also` (P13's editor workspaces) behave exactly as before.

**Shared builder.** `ProjectDataCandidates.Build` (`Packs/Detectors/ProjectData.cs`) makes the "deleted" (ticked) and
"idle" (unticked) candidates with one part per project. `workspaceStorage` now uses it with the same texts and checks.
A project on a drive that isn't connected is never called deleted.

**Detector `agentConversations`** (Antigravity 2).
- Reads `%USERPROFILE%\.gemini\antigravity\conversation_summaries.db` (`conversation_id`, `project_id`,
  `workspace_uris`) and project JSON in `%USERPROFILE%\.gemini\config\projects`.
- It collects every file and folder named after a conversation ID under the data folder's subfolders.
- Groups by project. Deleted projects include the project's JSON; idle means 90 days. Remote and folderless conversations
  are left alone and counted in a check. It requires Antigravity to be installed.

**Detector `claudeSessions`** (Claude Code).
- Scans `%USERPROFILE%\.claude\projects\<folder>\<uuid>.jsonl` (and its `<uuid>` folder). A session is used only when
  the first `cwd` it records (read from the first 512 KB) encodes to its folder's name. Claude Code turns every
  character that isn't an ASCII letter or digit into `-`; the comparison ignores case.
- Deleted (ticked) or idle 90 days (unticked). A project used in the last day is left out whole. `memory\` is never
  offered.

**Safety rule.** `SafetyPolicy.IsProtectedClaudeData`: under `%USERPROFILE%\.claude\projects` only
`<folder>\<uuid>.jsonl` or `<folder>\<uuid>` may be removed, whatever a rule (or a user pack) says.

**Detector `agentWorktrees`.**
- Scans `<project>\.claude\worktrees\<name>` that hasn't changed in 14 days, under Settings' project folders or the rule's
  roots (depth 4).
- `AgentWorktree.ProblemAsync` (read-only git through `IGit`/`GitCli`) offers a worktree only when all of these hold:
  - `.git` is a `gitdir:` file;
  - it is not locked;
  - `status --porcelain --untracked-files=all` is empty;
  - `branch -r --contains HEAD` is non-empty.
- If git fails or isn't installed, the worktree is left alone. Files that git ignores are a warning.
- The `Cleaner` runs the same check again for every `.claude\worktrees\<name>` path right before it moves anything. If
  it finds a problem, it refuses the whole action and nothing changes.

**`claude-desktop-vm`.** A size-only notice (over 2 GB, Claude installed) for `%APPDATA%\Claude\vm_bundles` and the
Store build's copy. The only action is the manual "Show in File Explorer". The existing `IsInClaudeVm` refusal keeps it
non-removable on Windows.

**SQLite.** P/Invoke of Windows' own `winsqlite3.dll` (`Platform/WinSqlite.cs`, `LibraryImport`, System32 only), so
it works with AOT and adds no package.
- The live database is never opened. `QueryCopy` copies the db, `-wal` and `-shm` (shared read) into a temp folder,
  queries the copy read-only and deletes the folder.
- If the DLL or the db is missing, or an IO error occurs, the result is null and the detector offers nothing.

**Rules.**
- `63-editor-workspaces.yml`: `antigravity-conversations-missing` / `-idle`.
- New `68-ai-leftovers.yml`: `claude-code-history-missing` / `-idle`, `agent-worktrees`, `claude-desktop-vm`.

**Not part of the port.** The Mac skips `/Volumes/`. Windows instead treats a disconnected drive or a `\\server` path as
"unknown", never as deleted.

**Build fix.** NuGet audit now flags YamlDotNet 16.3.0 (GHSA-r5w3-c3gf-w53h), and the audit warning fails restore as an
error. This broke every job on this branch and will break main and other branches too. `Directory.Packages.props` now
pins 18.1.2, the first version without the advisory. `YamlReader` uses only the low-level parser events, which are
unchanged.

## Tests
- **Core** (`tests/DevSweep.Core.Tests/Packs/AgentDataTests.cs`):
  - part `Also` sizing, `ChosenPaths`, foreign parts and `Covers`;
  - folder-name encoding and `cwd` reading;
  - safety: allowed and refused paths under `.claude\projects`;
  - Antigravity project JSON;
  - SQLite: a fixture db created in the test with the real schema, read through `QueryCopy` while another handle holds
    the file open. The original is unchanged and no temp files are left;
  - worktree checks with a fake git;
  - the rules load as intended.
- **Accuracy** (`tests/DevSweep.Accuracy/Rules/AgentDataRuleTests.cs`, real NTFS, fake profile, real git):
  - Claude Code deleted and idle;
  - memory is refused even when a finding names it;
  - Antigravity grouping, then cleaning a ticked part removes all its files and an unticked part removes none;
  - nothing is offered without the app or the index;
  - worktrees: clean and pushed is offered; untracked, unpushed, locked, plain folder and fresh are not; a file added
    after the scan stops the clean;
  - the Claude VM notice is manual only and the guard refuses it.
- **App**: `PartsViewModelTests.An_agent_project_is_one_part_and_ticking_it_cleans_all_its_files`.

## Screenshots (looked at)
Branch `windows-screenshots`, folder `windows-p15-agent-data/{light,dark,hc}`.
- `inspector-agent-data`: "Claude Code chat history for deleted projects", 578 MB.
  - Checks: the folder is gone, only saved sessions are removed, each project can be left out, and 1 project used in the
    last day was left alone.
  - Two projects with "no longer on this PC · N sessions · last used ...".
- `inspector-claude-vm`: "Claude app's virtual machine", 9.6 GB, "Holds your data". The warning says DevSweep never
  removes it, and the only action is the `explorer.exe` command.
- `review-agent-data`: Claude Code shows "All 2 projects selected" (578 MB). Antigravity shows "1 of 2 projects
  selected", with mobile-app (9 conversations, 734 MB) ticked and design-system unticked. The button reads
  "Clean 3 items". The tour asserts that the plan removes exactly the ticked project's 27 files.
- Light, dark and high contrast are all readable. In high contrast the checkboxes and focus rectangles are visible.

## Not verified
- No real Antigravity 2 or Claude Code profile on a Windows machine. The layouts follow the Mac port and the Mac's
  observed files.
- The SQLite copy was tested with a db that has no live `-wal`, because the fixture is written and closed. The copy
  carries `-wal`/`-shm` when present, but a db with uncheckpointed WAL pages was not exercised.
- Whether Antigravity on Windows writes Windows-style `file:///c%3A/...` URIs in `workspace_uris` is assumed from VS
  Code's format.
