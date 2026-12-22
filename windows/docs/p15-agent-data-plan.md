# Plan: what AI coding tools leave behind (P15)

Status: **done** on branch `windows-p15-agent-data` (not merged). What shipped and how it was checked: [p15-agent-data.md](p15-agent-data.md).
Mac sources: `3f47a67` "Find Antigravity 2 conversations left for deleted and idle projects" and `edc3959` "Find what AI
coding tools leave behind: Claude Code history, agent worktrees, the Claude VM". P14 (more caches, AI tool old builds,
dev-app caches, emulators, logs, build folders, open-files snapshot) is a separate branch; nothing here overlaps it.

## 1. Mac change → Windows equivalent

| Mac | Windows | Status |
|---|---|---|
| `FindingPart.also`: a Review piece covering several files, measured, cleaned and kept out together; `Candidate.partExtras` / `keepPaths` keep them in step | `FindingPart.Also` (optional list) and `AllPaths`. A detector puts every file of every part in `Candidate.Paths` and the extra ones in each part's `Also`. `FindingParts.Measured` sizes a part as the sum of all its paths and drops paths claimed by an earlier rule; a part whose main path is gone is dropped. `PlannedAction.ChosenPaths` expands the ticked parts to all their paths; a selected path that isn't a part's main path is refused as foreign. History names each file after its part | done |
| Editor and agent project data share one candidate builder (`projectDataCandidates`) | `ProjectDataCandidates.Build` (Packs/Detectors), used by `workspaceStorage` (same texts and checks as before) and the two new detectors | done |
| `agentConversations`: Antigravity 2 conversation files named after the conversation ID under `~/.gemini/antigravity/<sub>/` (`conversations/<id>.db`, `brain/<id>/`, `annotations/<id>.pbtxt`...), indexed in `conversation_summaries.db` (`conversation_id`, `project_id`, `workspace_uris`) read **from a copy with its -wal**; projects are JSON in `~/.gemini/config/projects` (`id`, `name`, `projectResources.resources[].*.folderUri`). Grouped by project; deleted (ticked, project entry included) or idle 90 days (unticked); remote and folderless conversations skipped | Same detector, `%USERPROFILE%\.gemini\antigravity` and `%USERPROFILE%\.gemini\config\projects`. `file:///c%3A/...` URIs decoded with the workspaceStorage decoder; anything else (remote, `file://host/`) makes the conversation or project "remote" and it is skipped. A project on a drive that isn't connected is never called deleted. One part per project; its `Also` holds every other file of its conversations (and, when deleted, the project's JSON). `requireApps` as `antigravity-caches` (Antigravity installed) | done |
| SQLite via the system SQLite3 module | **P/Invoke Windows' own `winsqlite3.dll`** (see 2) | done |
| `claudeSessions`: `~/.claude/projects/<encoded path>/<uuid>.jsonl` (+ folder `<uuid>/`), only when the session's first recorded `cwd` encodes to its folder's name; deleted (ticked) / idle 90 days (unticked); a project used in the last day left out whole; `/Volumes/` skipped | Same, `%USERPROFILE%\.claude\projects`. Claude Code encodes a path by turning every character that isn't an ASCII letter or digit into `-`, so `C:\Users\me\my_app` is `C--Users-me-my-app` (compared ignoring case, as NTFS does). A `cwd` on a drive that isn't connected or on a network share (`\\server\...`) is never called deleted. `memory\` and anything that isn't `<uuid>.jsonl` or `<uuid>` is never offered | done |
| Safety: under `~/.claude/projects` only `<project>/<uuid>.jsonl` or `<project>/<uuid>` may be removed, whatever a rule says | `SafetyPolicy`: relative to the profile, `.claude\projects\...` is refused unless it is exactly `.claude\projects\<folder>\<uuid>.jsonl` or `.claude\projects\<folder>\<uuid>` (memory and everything else refused). `.claude` itself was already a protected dot-folder root | done |
| `agentWorktrees`: `<project>/.claude/worktrees/<name>` idle 14 days, only clean (no changes, no untracked files), unlocked and with HEAD on a remote branch; files git ignores are a warning; checked again right before removal (`Safety.recheck`) | Same detector over Settings' project folders or the rule's roots (the `stale-project-artifacts` roots), depth 4. The check (`AgentWorktree.ProblemAsync`) runs git through the Projects `IGit` / `GitCli` (read-only, no prompts, no optional locks): `.git` must be a `gitdir:` file, no `locked` file in its admin folder, `status --porcelain --untracked-files=all` empty, `branch -r --contains HEAD` non-empty; any git failure or no git means "left alone". The `Cleaner` runs it again for every path that is a `.claude\worktrees\<name>` folder before anything is moved, and refuses the action when it finds a reason | done |
| Size-only notice for the Claude app's `vm_bundles` (over 2 GB), manual "Show in Finder" | `claude-desktop-vm` (`paths` rule, 2 GB, Claude installed) for `%APPDATA%\Claude\vm_bundles` and each Store build's `...\LocalCache\Roaming\Claude\vm_bundles`. The only action is manual "Show in File Explorer". **It is never removable on Windows**: `SafetyPolicy.IsInClaudeVm` and `SafetyContextFactory.ClaudeVmBundles` already refuse it and anything containing it, so even a user pack can't add a removal | done |
| Rules `63-editor-workspaces.yml` (Antigravity conversations) and `68-ai-leftovers.yml` | `rules/packs/63-editor-workspaces.yml` gets `antigravity-conversations-missing` / `-idle`; new `rules/packs/68-ai-leftovers.yml` with `claude-code-history-missing` / `-idle`, `agent-worktrees`, `claude-desktop-vm` | done |
| Tests | Core: path encoding, cwd reading, the safety rule (allowed/refused paths), part `Also` sizing and chosen paths, SQLite reading of a fixture db created in the test with the same schema. Accuracy (real NTFS, fake profile): each detector end to end, the cleaner removing every file of a ticked part and nothing of an unticked one, worktrees with real git (clean+pushed offered; untracked, unpushed, locked, plain folder refused; work added after the scan stops the clean) | done |
| Release notes | `docs/release-notes/NEXT.md`, own section | done |
| App | Sample items (Claude Code history with parts, Antigravity conversations, an agent worktree, the Claude VM notice); tour shots `inspector-agent-data` and `review-agent-data` in light, dark, high contrast | done |

## 2. SQLite: `winsqlite3.dll`, not Microsoft.Data.Sqlite

- `winsqlite3.dll` ships in `System32` on every Windows 10 and 11 (Windows itself uses it), so nothing is bundled and
  the app and CLI stay the same size.
- Six `LibraryImport` functions (`open_v2`, `prepare_v2`, `step`, `column_text`, `finalize`, `close_v2`) are
  source-generated P/Invokes: Native AOT and trim safe, no reflection. Microsoft.Data.Sqlite would add
  SQLitePCLRaw and a native `e_sqlite3.dll` per architecture for six calls.
- Loaded only from System32 (`DefaultDllImportSearchPaths(System32)`), so a planted DLL is never picked up.
- The live database is **never opened**: `conversation_summaries.db` and its `-wal` (and `-shm`) are copied to a
  new folder under `%TEMP%` (read with sharing allowed, so a running Antigravity isn't disturbed), the copy is opened
  `SQLITE_OPEN_READWRITE` (needed for SQLite to apply the copied `-wal`), read, closed and the folder deleted.
  If the DLL can't be loaded or anything fails, the detector finds nothing.

## 3. Windows paths

- Antigravity 2: `%USERPROFILE%\.gemini\antigravity\conversation_summaries.db`, `...\antigravity\<sub>\<uuid>[.ext]`,
  projects `%USERPROFILE%\.gemini\config\projects\*.json`.
- Claude Code: `%USERPROFILE%\.claude\projects\<encoded path>\<uuid>.jsonl` and `<uuid>\`; `memory\` never.
- Agent worktrees: `<project>\.claude\worktrees\<name>` in the project folders.
- Claude app VM: `%APPDATA%\Claude\vm_bundles` (and Store builds); shown with its size, never removed.

## 4. Order

1. This plan. 2. Engine `Also` + shared builder + safety rule + SQLite + three detectors + rules + tests.
3. App sample items + tour shots. 4. Look at the screenshots, write `p15-agent-data.md`.
