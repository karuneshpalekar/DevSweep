# Plan: Projects as fast and responsive as the Mac (P10)

Status: **merged 2026-11-30.** Approved: D1 cache + staged, D2 sizes in the background (recommended)**. User report: "The project feature feels very slow and non
responsive compared to that of Mac."

## 1. Why it is slow today (from the code)

`ProjectsViewModel.LoadAsync` → `CoreProjectsSource.LoadAsync` → `ProjectsService.ScanAsync` does everything before
the first row appears:

1. `ProjectFinder.Find` over the project folders and remembered repos.
2. For **every** clone, `CloneInspector.InspectAsync`: a full walk of the folder to measure it (`Measure`, up to
   **60 s per repo**, 4 at a time; a 7 GB repo with `node_modules` takes long) plus several `git` commands
   (origin, last commit, safety: status, unpushed per branch, stashes, worktrees…).
3. GitHub: accounts, a token per account, every repository page of every account.
4. Then `RefreshIdleAsync` re-measures every idle project **exactly** for the Cleanup tab.

And after **any** action (Remove, Push, Download, Publish, Add by URL, deep search), `ReloadAsync` runs all of it
again; the row stays on "Removing…" until the whole reload ends (the user's earlier "it has been deleting for a
while").

The Mac (`App/AppModel.swift` `refreshProjects`, `removeFromMac`, `markRemoved`): stage 1 shows the clones on the Mac
at once, stage 2 adds GitHub when it answers; after an action it updates that row immediately and refreshes quietly
in the background (a refresh asked during one is queued, never overlapping).

## 2. The fix

1. **Instant first paint.** Keep the last snapshot in `projects.json` (already the store) and show it the moment
   Projects opens, with a small "Checking…" ring in the subtitle, then replace it as fresh results arrive. First
   launch with nothing cached: the loading state until stage A ends (seconds, not minutes).
2. **Staged, streaming load, cheapest first** (each stage updates rows as it goes, never blanks the list):
   - A. Discovery: path, name, origin, branch (reading `.git` files, no walk) → rows appear.
   - B. Safety per repo (`git status`, unpushed, stashes) in parallel → each row's status tag fills in; rows not
     done yet show a small ring instead of a tag.
   - C. GitHub repositories, per account, in parallel → "On GitHub" rows and counts fill in.
   - D. Sizes: measured in the background, **largest-age-first is not needed**; overview mode with a short time
     limit per repo (then "at least N GB"), cached by folder + last-write time so a repo that didn't change is not
     walked again.
3. **Actions update one row, not everything.** Remove: the row shows "Removing…", then disappears (or becomes "On
   GitHub" with Download) the moment the move finishes, as on the Mac; then that one repo's record and History are
   updated. Push/Download/Publish: re-check only that repo. A full refresh, if needed, runs quietly in the background;
   a refresh asked for during one is queued (Mac `refreshQueued`), never overlapping.
4. **Cleanup tab** uses the sizes from stage D; exact measurement only for the projects you select to remove (in
   Review), not for every idle project on every load.
5. **UI never waits on work:** search filters as you type with no lag (debounce ~120 ms, filtering off the UI thread
   for big lists), the list is virtualised, opening a project's panel never runs git on the UI thread, buttons
   stay usable while a refresh runs.
6. **Measured, not guessed:** timings logged per stage (first rows, safety done, GitHub done, sizes done);
   accuracy tests with 40 fake repos (some large) assert first rows appear before sizes/GitHub finish and that a
   removal updates the list without a full reload; the screenshot tour shows the cached list with "Checking…" and
   rows with pending status.

## 3. Decisions

- **D1.** Show the last-known list instantly from the cache while refreshing (recommended). The Mac doesn't do this;
  it makes Windows feel faster than the Mac on every open after the first.
- **D2.** Sizes after the rows, measured in the background with a short limit and cached (recommended), so a big repo
  never holds the list.

## 4. Delivery

Branch `windows-p10-projects-speed`, one subagent (sub-chat), CI green, the coordinator checks screenshots and
timings, then merges into `windows`.
