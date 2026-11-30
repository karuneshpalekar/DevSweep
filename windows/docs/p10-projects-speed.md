# P10: Projects as fast as the Mac (faster on repeat opens)

Branch `windows-p10-projects-speed`. Spec: `p10-projects-speed-plan.md` (D1 cache + staged, D2 sizes in the background, both approved).

## What changed

- **Instant first paint from a cache (D1).** Each refresh of the usual folders saves the list, GitHub's repositories, the accounts
  and the measured sizes in `%LOCALAPPDATA%\DevSweep\projects-cache.json` (`ProjectsCache`, source-generated JSON, computed
  properties not written), next to `projects.json` and owned by `ProjectStore`. Opening Projects shows that list at once with
  "· Checking…" and a small ring after the subtitle (`Ds.BusySubtitle`), then replaces it as the refresh goes. Before the list is
  shown, every cached on-disk project's `.git` is looked at; a folder that is gone (removed by DevSweep or in File Explorer) is shown as
  removed: on GitHub with Download, or not at all for a folder that was only on this PC. A removal also marks the cache at once.
  A CLI run on chosen folders (`--root`) saves sizes only, never the list. With nothing cached, the first open shows the loading state
  until stage A ends.
- **Staged, streaming refresh** (`Core/Projects/ProjectsScan.cs`, `ProjectsService.ScanAsync`):
  - A. `ProjectFinder.Find` as before, then for each clone only what can be read without git or a walk: `origin` from `.git\config`
    (worktrees and submodules follow `gitdir`/`commondir`), git's HEAD/index times, and the size from the cache when the folder's
    stamp (newest write time of the folder, `.git` and `.git\index`) is unchanged and the entry is under 3 days old. Rows appear with
    the safety check pending.
  - B. `CloneInspector.CheckAsync` per clone in parallel (4 to 8 at once): `origin` from git, last commit, the safety check. A clone
    that may hold OneDrive files (reached through a cloud folder, `.git` a placeholder, a reparse point on its path, or under a
    `%OneDrive%` folder) is still walked first and never touched by git when it holds placeholders.
  - C. GitHub runs while B runs: accounts, then every account's token and repository pages in parallel. Until it answers, the
    GitHub-only rows are the cached ones, so they don't vanish and come back.
  - D. Sizes after B, in the background: overview walk with a 5 s limit per folder (4 at a time), then the folders that ran out of
    time again with 60 s (2 at a time). Measured sizes go into the cache; an unchanged folder is never walked again.
  - Each stage reports a whole snapshot through `ProjectsScanOptions.Updates` (row-by-row updates at most every 100 ms, stage ends
    always). The view model applies them on the UI thread in order and replaces the list in place: same rows, same order rules,
    selection kept, never blank.
- **Rows and panel.** A row whose check is still running shows a small ring instead of a status tag (never a tag that could read as an
  answer; never safe). A size still being measured reads "measuring…"; the subtitle total says "at least" while any size is pending or
  incomplete. The panel says "Checking whether everything in it is on the remote…" with a ring and offers no Remove until checked.
  The subtitle says "· Checking…" until B and C are done, then "· Measuring sizes…".
- **Actions update one row** (the Mac's `markRemoved`): Remove marks the row the moment the folder has moved (GitHub repo: "Only on
  GitHub" with Download; a local-only folder leaves the list). Download and Publish re-check only that folder (`InspectAsync`);
  Publish turns the folder's "only on this PC" row into the GitHub one. Add by URL adds one row. Fetch now updates one row. Push starts
  a quiet per-repo check every 4 s (up to 3 min) and updates that row when the commits are on the remote. Remove all safe (Cleanup)
  marks every removed row. Nothing reloads the whole list. Actions taken while a refresh runs stay applied to its later stages.
- **Refreshes never overlap.** A refresh asked for while one runs is queued and runs after it (Mac `refreshQueued`); the list stays.
  A failed refresh with a list on screen keeps the list and says so in a notice.
- **Cleanup tab** uses stage D's sizes (`IdleAsync(exact: false)`), shown with "≈"; the exact size is what the cleaner measures when it
  removes.
- **UI never waits:** search filters 120 ms after the last key (`ProjectListTab.SearchDelayMs`), the filtered list is cached until the
  data or a filter changes, the list stays virtualised, every git/remove/download/publish call goes through `Task.Run` in
  `CoreProjectsSource`, and the editors are detected in the background when a refresh starts (the panel used to detect them on the UI
  thread the first time it opened).
- **Timings:** every refresh writes a line to `%LOCALAPPDATA%\DevSweep\projects-timings.log` (last 200 kept) and to
  `ProjectsSnapshot.Timings`; `devsweep projects` prints it as `stages: …`.

## Tests

- `tests/DevSweep.App.Tests/ProjectsStagedLoadTests.cs`: cached list first with "Checking…"; rows update in place stage by stage and
  the list never blanks; Remove changes one row without a reload (GitHub repo and local-only folder); a removal during a refresh stays
  removed when later stages arrive; a refresh asked during one is queued and never overlaps; Download re-checks only that folder;
  `MarkRemoved`/`Upsert`.
- `tests/DevSweep.Accuracy/Projects/StagedScanTests.cs` (real NTFS, real git): 40 clones, 3 with 4,000 extra files. Stage A reaches the
  caller before any folder is walked, with every check and size pending; the finished list has every check and size; a second refresh
  walks no folder and takes all 40 sizes from the cache; a changed folder is the only one walked again. A cached list never shows a
  folder deleted in File Explorer as present.
- Tour: `projects-cached-checking` and `projects-pending-status` in light, dark and high contrast.

## Stage timings seen in CI

Accuracy test on the GitHub Windows runner (run 46423882082, 40 real clones, 3 with 4,000 extra files, no GitHub):

| Refresh | First rows | Safety done | GitHub | Sizes done | Measured / from cache |
|---|---|---|---|---|---|
| First (nothing cached) | 0.01 s | 12.62 s | skipped | 12.71 s | 40 / 0 |
| Second (nothing changed) | 0.01 s | 10.91 s | skipped | 10.92 s | 0 / 40 |
| One folder changed | 0.01 s | 10.51 s | skipped | 10.51 s | 1 / 39 |

Stage A reached the caller 48 ms after the start; the first folder walk began at 12.6 s, after every check. Before P10 the first row
appeared only after all of it. The safety checks (about 8 git processes per clone, 4 to 8 clones at once on the runner's 4 cores) are
now the slowest stage; they fill in row by row behind the list. The app shows the cached list before any of this starts.

## What the screenshots show

Looked at `projects-cached-checking` and `projects-pending-status` in light, dark and high contrast (branch `windows-screenshots`,
`windows-p10-projects-speed/`):

- Cached: the full list with its status tags, sizes and ages, the filters and counts, and the subtitle "11 on this PC · 10.1 GB ·
  Checking…" with a small ring after it. No loading state. (In light, the first-run question card is also above the list.)
- Pending: the same rows, same order; web-shop, inventory-api, payments and the WSL row keep their tags; scratch-notes, some-lib and
  landing-page show a small blue ring where the tag goes; landing-page's size reads "measuring…"; the subtitle says "at least 5.7 GB ·
  Checking…". In high contrast the tags are outlined and the rings use the highlight colour.
- The tour log: "the cached list stays on screen with '· Checking…'; 5 rows show a pending ring" (light; 7 in dark and high contrast,
  where more rows fit), search through the box still filters with the 120 ms delay, and the contrast check: 0 offenders.

## Not verified

- A real PC with many large repositories, OneDrive, and real GitHub accounts: the stage order and the cache are covered by tests, the
  speed on a real SSD is not.
- The size stamp misses changes deep inside a folder that don't touch the folder itself, `.git` or the index (for example `npm
  install` into an existing `node_modules`); such a size is refreshed when the folder changes at the top or after 3 days.
- Push's follow-up check only notices the push while the app runs and within 3 minutes.
