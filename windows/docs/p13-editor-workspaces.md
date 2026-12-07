# P13: editor data for deleted and idle projects (done)

Plan: [p13-editor-workspaces-plan.md](p13-editor-workspaces-plan.md). Mac source: commit `a9d56be`.
Branch `windows-p13-editor-workspaces` (not merged into `windows`).

## What changed

**Engine: parts.**
- `FindingPart(Path, Title, Subtitle, Size, Kind, SelectedByDefault)` on `Finding.Parts`; detectors set `Candidate.Parts`
  and `Candidate.PartKind`. `FindingParts.Measured` gives each part the size of its path from the scan's walk (and again
  after Review's exact re-measure) and drops parts whose path was claimed by an earlier rule or vanished.
  `Finding.SizeOf(chosen)` is the size of a set of parts.
- `PlannedAction` has a third, optional `SelectedParts` (null = whole item, as before, so every existing caller and the
  CLI are unchanged). `ChosenPaths`, `ChosenSize`, `ForeignPart`, `NothingChosen`.
- `Cleaner`: removes only `ChosenPaths`; refuses the whole action (nothing changed) when a selected path is not one of the
  finding's own paths, or when nothing is selected. The reconciliation's shown size is the chosen size. History: each
  `MovedItem` carries the part's `Title`, and the entry title says "(2 of 3 projects)" when only some went; History rows
  show "title · path".
- `ReviewPlanner`: plans only the chosen paths; a foreign path is Blocked; an item with no part ticked stays in its group
  (so it can be ticked) but is `Skipped`, has no operations and is not in `Runnable`. `ReviewItem.Bytes` follows the ticks.
- Rule YAML is unchanged; no new rule keys apart from the new detector's options.

**Detector `workspaceStorage`** (`Packs/Detectors/WorkspaceStorageDetector.cs`): options `paths`, `app`, `staleDays`,
`requireApps`/`requireAppExes`/`requireAppPackageIds` (the installed-app check is now shared as
`PathsDetector.RequiredAppIsThere`). For each `<hash>` folder (never a link, junction or cloud placeholder) it reads
`workspace.json` (`folder` or `workspace`), decodes `file:///c%3A/...` (percent escapes, drive letter upper-cased);
`vscode-remote://`, other schemes and `file://host/...` are left alone and counted in a check. A project on a drive that
isn't connected, or on a network path, is never called deleted (counted in a check). Last opened is the newest write time
of `state.vscdb`, `state.vscdb.backup`, `workspace.json` and the folder. Names: folder name, `.code-workspace` file name
without extension, "Untitled workspace" for the editor's own `Workspaces\<id>\workspace.json`. One candidate per rule,
one part per project, subtitles "<path> · no longer on this PC · last opened 3 months ago" / "<path> · last opened 4
months ago"; checks as on the Mac with "this PC".

**Rule pack `rules/packs/63-editor-workspaces.yml`** (18 rules): `<id>-workspaces-missing` (ideVersions, leftover,
5 MB, trash, every part ticked) and `<id>-workspaces-idle` (holdsData, 20 MB, staleDays 90, trash, nothing ticked) for
vscode, vscode-insiders, cursor, windsurf, antigravity, kiro, trae and void (the Mac has the idle rule only for four of
them; the plan asked for all eight), blockers and requireApps copied from 61-ide/62-ai-editors; and size-only
`cursor-global-state` / `antigravity-global-state` (`globalStorage\state.vscdb` over 500 MB, manual "Open Cursor" /
"Open Antigravity", never deleted).

**App.**
- `CleanupKinds`: ideVersions rebuilds → Caches, leftover → Leftovers, else Old versions.
- `PartChoices` (shared by Clean up and Review): a part starts as its rule says the first time a scan shows it; after
  that only the user changes it, so a re-scan never re-ticks what was unticked; choices for parts that are gone are
  forgotten. The Clean up selection size follows the ticks.
- Inspector: "N projects" with each project, its subtitle and size, then "All are selected. Untick any you want to keep
  in Review." or "None is selected. Tick the ones to remove in Review.".
- Review: a part picker per item (an expander, open by default, remembered across redraws) with Select all / Select none
  and a checkbox per project; label "All 4 projects selected" / "1 project selected" / "2 of 4 projects selected" /
  "No projects selected, so nothing here is cleaned" (warning colour). Ticking re-plans that item, so its size, the
  group size, the subheading, the operations and the Clean button follow; Clean passes the ticked paths.
- Sample data: "VS Code data for deleted projects" (3 parts, ticked) and "Cursor data for projects not opened lately"
  (2 parts, unticked). Tour shots `inspector-parts` and `review-parts` in light, dark and high contrast; the tour
  asserts the inspector notes, the Leftovers / Old versions grouping, the two picker labels, that the clean plan holds
  only the VS Code item with the two ticked projects (not the unticked one, not the idle item) and "Clean 1 item".

**Tests.** Core: URI decoding (`%3A`, `%20`, `%2B`, `%23`, trailing slash, bare drive), remote and non-local URIs,
workspace.json keys, names, part sizing, plan chosen paths/sizes, planner skip and foreign path. Accuracy (real NTFS):
deleted projects are one item with ticked parts (folder, `.code-workspace`, a name with a space, untitled), idle start
unticked, recent and remote ignored, nothing when Cursor isn't installed, the chat database is manual only; cleaner
removes only ticked parts, names them in History, refuses a foreign path and an empty selection. App: picker wording,
inspector notes and grouping, defaults applied once across re-scans, Review sizes/labels/Clean label follow the ticks,
clean outcome holds only the ticked parts, Select none / Select all, expanded state kept.

## What I saw (CI screenshots)

- `inspector-parts` light/dark/hc: 636 MB VS Code item under "Leftover from a removed app", the four checks, "3
  projects" with payments-api 412 MB, old-web-prototype 186 MB, Untitled workspace 38 MB (its long subtitle ends with
  "…"), then "All are selected. Untick any you want to keep in Review.". Readable in all three.
- `review-parts` light/dark/hc: "Review 2 items", "450 MB moves where you can restore it", one Recycle Bin group of 450 MB;
  VS Code picker "2 of 3 projects selected" with old-web-prototype unticked and the row at 450 MB; Cursor picker "No
  projects selected, so nothing here is cleaned" in the warning colour (system text colour in high contrast), Select none
  greyed out, row size "—"; button "Clean 1 item". Contrast check: 0 offenders.
- Small visual nit: the row's size column sits right of the picker, so the two rows' pickers have slightly different
  widths ("450 MB" vs "—").

## Not verified

- Real VS Code/Cursor profiles on a real PC (the detector ran only on CI fixtures and unit tests).
- Clicking the checkboxes by mouse in the running app: the tour drives the view model (`SetPartAsync`), not pointer
  input; a click re-renders the sheet, so keyboard focus on the clicked box is lost after each toggle.
- Parts are not shown in the CLI's scan output or JSON (`devsweep scan`), and the CLI cleans whole items as before.
- The sum of part sizes equals the finding size except for files hard-linked between parts (counted once in the total).
