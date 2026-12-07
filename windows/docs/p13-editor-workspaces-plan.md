# Plan: editor data for deleted and idle projects (P13)

Status: **started 2026-12-07** (user: "compare with the latest feature on Mac and start working on it").
Source: Mac commit `a9d56be` (2026-12-06) "Find editor data left for deleted and idle projects; stop scans hanging
on permission prompts". The Mac commits after the last port (`2cd3cdd`) are `937ed77` (About this scan dropped,
already done on Windows), `37d1560`/`1d4be3b` (Mac version bump) and `a9d56be` (this plan).

## 1. What the Mac commit does, and where Windows stands

| Mac | Windows today | Plan |
|---|---|---|
| `workspaceStorage` detector: VS Code, Cursor, Antigravity, Windsurf, Kiro, Trae, Void, VS Code Insiders keep a folder per project under `User/workspaceStorage/<hash>` (index, extension data, AI chat history), with `workspace.json` naming the project (`folder` or `workspace`, a `file://` URI). Remote ones (SSH, containers, WSL) are never touched | nothing | new detector `workspaceStorage`, Windows paths `%APPDATA%\<App>\User\workspaceStorage`, `file:///c%3A/...` URIs decoded; `vscode-remote://` skipped |
| Rule per editor: **data for deleted projects** (folder gone), risk leftover, ticked; **data for projects not opened in 90 days**, risk holds data, nothing ticked until chosen in Review | nothing | rule pack `rules/packs/63-editor-workspaces.yml`, 16 rules, `requireApps` and blockers like `62-ai-editors.yml` |
| One item per rule with **parts**: one per project, named ("payments-api", "Untitled workspace", a `.code-workspace` name), subtitle with the path and "last opened 3 mo ago" | **Windows findings have no parts** (P4 noted this; the Review per-profile picker of the original brief was not possible) | add parts to the engine (Finding, Candidate, scanner, cleaner removes only ticked parts) and a part picker in Review and the inspector |
| Parts can start unticked (`selectedByDefault`), applied once per part | n/a | same |
| Size-only notices: Cursor's and Antigravity's chat database (`User/globalStorage/state.vscdb`) over 500 MB, manual action (delete old chats in the app) | nothing | 2 rules, manual action "Open Cursor" / "Open Antigravity" |
| Editor leftovers (risk leftover in ideVersions) listed under Leftovers | ideVersions: rebuilds → Caches, else Old versions | rebuilds → Caches, leftover → Leftovers, else Old versions |
| Hard time limits on measuring and folder checks (macOS permission prompts) | checks stop after 90 s, measuring after 60 s already; Windows has no permission prompts | no change |
| Review wording "1 project selected" | n/a | part picker wording: "All 4 projects selected", "1 project selected", "2 of 4 projects selected", "No projects selected, so nothing here is cleaned" |

## 2. Work (one sub-chat, branch `windows-p13-editor-workspaces`)

1. Engine: `FindingPart(Path, Title, Subtitle, Size, Kind, SelectedByDefault)`; `Candidate.Parts`, `PartKind`;
   the scanner sizes each part; the cleaner takes the chosen parts (a plan action carries the selected paths) and
   never removes an unticked part; History records the parts removed.
2. Detector `workspaceStorage` (options: `paths`, `app`, `staleDays`, `requireApps`*) and the rule pack.
3. App: inspector lists the parts ("All are selected…" / "None is selected. Tick the ones to remove in Review.");
   Review shows a part picker per item with Select all / Select none; the item's size follows the ticked parts;
   defaults applied once per part (a re-scan doesn't re-tick what you unticked).
4. Grouping change for leftovers.
5. Tests: detector on fake trees (missing, idle, recent, remote, untitled, `.code-workspace`, URI decoding, app
   not installed), cleaner removes only ticked parts, view model defaults and wording; tour shots of the inspector and
   Review with parts in light, dark, high contrast.

Later (not in this plan unless the user asks): use parts for the browser caches (one checkbox per Chrome/Edge/Brave
profile in Review, as the original brief asked).
