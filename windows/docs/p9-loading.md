# P9: loading states like the Mac

Branch `windows-p9-loading`. Spec: `p8-sidebar-and-loading-plan.md`, section P9 (decision D2: "like the Mac").

## What changed

- **One loading state** (`LoadingState` in `Design/Components.cs`): a centred ring, a title, one status line and an
  optional calm hint (amber `DsWarningBox` with a clock icon). `Ds.Ring(size)` gives the system `ProgressRing` at 40 px (first
  scan), 28 px (other first loads) or 16 px (beside a subtitle). In screenshot mode the ring is drawn as a still 30 % arc, so
  the shots are deterministic. With Windows animation effects off it stops spinning, as the system control does.
  `Ds.BusySubtitle(text, out ring)` puts a small ring after a page subtitle while the page refreshes and keeps its content.
  `Ds.PageHeader` now takes any element as the subtitle.
- **Skeletons gone**: `Ds.Skeleton`, its `Pulse` animation and the `DsSkeleton` style are deleted. They were used by Clean up,
  Projects (first load and the Cleanup tab's first measurement), Health (first check) and the package managers panel.
- **Clean up**
  - First scan: `LoadingState` "Scanning…" with the scan's status line ("Checking 22 of 60 · …", then "Measuring sizes · 14 of
    16 · Chrome cache"). The filter bar and the selection bar are hidden until there are results, as on the Mac.
  - The list of every check with its state (`ScanProgressView`, `CheckProgressViewModel`, `ScanViewModel.Checks`) and the
    progress bar are removed. Each check's result is still in the scan report (Settings, Troubleshooting, Copy scan report).
  - Scanning again: the results stay; the subtitle ends in "· scanning again" with a small ring after it ("Scanning again…" when
    the last scan found nothing, as on the Mac).
- **Slow-check hint** (the Mac's ScanStallHint): `ScanViewModel` now notes when each running name first appeared in the progress
  events and exposes `OldestRunning`, `OldestRunningSince` and `StallHint`. After 20 s on one check it says "Still on <check> after
  <n> s. Big folders take a while to measure; anything still going after a minute is listed with the size counted so far." The
  page calls `Tick()` every 2 s while scanning (not in screenshot mode, where the tour moves the clock: `ScanViewModel.Clock`).
  The hint shows under the status in the first-scan state and in Home's card.
- **Home**: the card shows a small ring and "Scanning · <status>" (and the hint), as on the Mac. There is no progress bar.
- **Projects**: the first load shows "Looking for your projects…" with one line. A refresh with projects on screen keeps them and
  shows a small ring after "· refreshing". The Cleanup tab's first measurement shows "Measuring your idle projects…", and measuring
  again puts a small ring after the summary.
- **Health**: the first check shows "Checking your tools…" with one line. "Check again" with results on screen keeps them (before,
  they were replaced) and shows a small ring after "Checking…". The package managers panel shows a small loading state.
- **History** loads synchronously, so it has no loading state.
- **Tests**: the checklist test is replaced by a status-line test, plus `A_check_running_for_20_seconds_gets_the_calm_hint` and
  `Scanning_again_keeps_the_results_and_says_so_in_the_subtitle` (`tests/DevSweep.App.Tests/ViewModelTests.cs`).
- **Tour** (`Shots/ScreenshotTour.Loading.cs`): `cleanup-scanning-first`, `cleanup-scanning-again`, `cleanup-scanning-slow`,
  `home-scanning`, `projects-loading`, `health-loading` and the new `health-checking-again`, each in light, dark and high contrast
  (the old `scanning` shot is replaced). The tour fails if:
  - the `DsSkeleton` style exists;
  - a first load does not show exactly one loading state with the expected title;
  - scanning again replaces the results;
  - the status line or the hint is missing;
  - any row of the old check list is on screen ("Checking…", "Done", "n items found", or a running check's own title).

## What the shots show (CI run on the first P9 commit)

- `cleanup-scanning-first` (light, dark): the page is empty apart from a centred blue ring, "Scanning…" and one grey line
  "Checking 22 of 60 · Large files in Downloads, Docker images". There are no stripes and no checklist, as on the Mac's
  NotScannedView.
- `cleanup-scanning-slow` (light, hc): the same, with "Measuring sizes · 14 of 16 · Chrome cache" and a soft amber box with the
  slow-check hint. In high contrast the box is outlined and the ring is in the highlight colour.
- `cleanup-scanning-again`: the results list unchanged, and "10 items · 56.9 GB can be cleaned · scanning again" with a small ring.
- `home-scanning`: the small ring and "Scanning · Checking 22 of 50 · npm cache" in the card, with the numbers and bars kept.
- `projects-loading`, `health-loading` (light, dark): a centred ring, a title and one line.
- `health-checking-again` (hc): the tools list stays, and "Checking…" has a small ring after it.
- The contrast check passed on every shot: 0 offenders across light, dark and high contrast.
- That first run showed the "Review 0 items" bar during the first scan. This is fixed in the next commit: the bar now waits for
  results.

## Not verified

- A real scan on a real PC: the spinning ring, the 2 s hint timer, and whether the engine's measuring events name the item being
  measured. If a measuring event has no running names, there is no hint for that phase. The Mac falls back to "measuring sizes".
- Narrow windows with a long subtitle: the subtitle and its ring sit in a horizontal stack and do not wrap.
- P8 (the custom sidebar) is merged into this branch from origin/windows with no conflicts. The P9 tour steps go through P8's
  `GoAsync`, and the merged commit's CI run (light, dark, hc shots) is the check that both work together.
