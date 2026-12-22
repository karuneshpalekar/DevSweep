# P25 plan: Ignored, easy to undo

Source: `mac-0.12-parity-plan.md`, milestone P25. Branch `windows-p25-ignored` off `main`. Only `windows/` changes.
P23 (Health, Security) is built in parallel, so Health and the CLI are left alone.

## What the Mac does

- **78b7f79 (0.12.0)**: `AppModel.ignore` remembers the finding and its index (`hiddenFindings`) before taking it out of
  the list, and sets `justIgnored`. Clean up shows a bar above the selection bar: "<title> will be left out of every
  scan." with **Undo** and a dismiss button; leaving the page clears it. `unignore` puts a remembered finding back at its
  old index without a scan. An item ignored before the last scan isn't known, so the Mac starts a scan (or queues one).
  A scan that was already running when something was ignored keeps that item out (its result is filtered by the ignore
  list, and the item is remembered as hidden). Clean up's filter bar gets an "N ignored" link. `IgnoredItem` turns an id
  into a title and a detail line (the path for a path key, otherwise the rule's category). Settings' Ignored items uses
  the same rows.
- **cdd8f90 (0.12.1)**: the "N ignored" link opens **Clean up, Ignored** instead of a popover. The sidebar always shows
  Clean up's rows when Clean up is open: before a scan "All" and "Ignored", after one the kinds and "Ignored" (with the
  count). The Ignored page lists items by name, the detail under each, **Stop ignoring** per item, a section header
  "Left out of every scan", and an empty state ("Nothing ignored. To leave something out of every scan, right-click it in
  Clean up and choose Always ignore. It moves here, so you can bring it back."). The subtitle reads "N items ignored".
  There is no "Stop ignoring all".

## Windows today

- `CleanUpViewModel.Ignore` writes `AppSettings.Ignored` (`IgnoredItem(Id, Title)`) and calls `ScanViewModel.Remove`.
  The engine leaves ignored ids out of a scan (`ScanOptions.Ignored`).
- Ignoring comes from the row's right-click menu ("Always ignore") and the inspector's "Always ignore this". Review has
  no ignore action, so the undo lives on the Clean up page for both.
- Stop ignoring is only in Settings, Ignored items, and it does not bring anything back until the next scan.
- The sidebar shows Clean up's kinds only after a scan with findings (`SidebarSubRows.For`).

## Windows work

1. **Hidden findings in `ScanViewModel`.** `IgnoredIds` (a function the Clean up view model sets) and a map
   `id -> (finding, index)`. `Show` keeps ignored ids out of the list and remembers them (so an item ignored while a scan
   ran stays out of its result), `Hide(id)` remembers and removes, `Unhide(id)` puts it back at
   `min(index, count)` and returns whether it could. A new scan replaces the map.
2. **Clean up view model.**
   - `Ignore` hides the finding and sets `JustIgnored` (`IgnoredRow`); `UndoIgnore()` takes the item off the ignore list
     and it comes back at its old place; `DismissUndo()`. Leaving Clean up, a new scan, or opening Ignored clears it.
   - Every change of the saved ignore list (Clean up, Settings, Health) goes through `AppSettingsStore.Changed`: ids that
     left the list are unhidden at once. One that the last scan never had gets the note "<title> will show after the next
     scan." on the Ignored page; one that came back says "<title> is back in Clean up." No scan is started (the Mac
     scans; the brief asks for the note, which also keeps a stop-ignoring from costing a full scan).
   - `ShowingIgnored`, `ShowIgnored()`, `ShowCleanup(kind)`, `IgnoredCount`, `IgnoredItems` (sorted by title, with a
     detail line: the finding's own subtitle when it was in the last scan, the path of a path key, "Health, Security ·
     <path>" for a security finding, "Idle project" for a project, otherwise the rule id), `StopIgnoring(row)`.
     The subtitle reads "N items ignored" / "Nothing ignored" while Ignored is open.
3. **Sidebar.** Clean up's rows are always there when Clean up is open: before a scan (or with nothing found) "All", then
   the kinds after a scan, then **Ignored** with its count (empty when 0). The tag is `cleanup:ignored`.
4. **Clean up page.** The command bar gets an "N ignored" link (after a scan, when anything is ignored). With Ignored
   open: no chips, search or selection bar; a "Left out of every scan" card of rows (title, detail, Stop ignoring), or the
   Mac's empty state; the note from step 2 as an informational banner. Before a scan the Ignored page works the same.
5. **Undo notice.** A closable informational `InfoBar` pinned above the selection bar: "<title> will be left out of every
   scan." with an **Undo** button. Closing it, leaving Clean up, ignoring another item or a new scan replaces or clears it.
6. **Settings.** The Ignored items section keeps its list (same saved list) and its footer points to Clean up, Ignored in
   the sidebar; stopping there now brings the item back at once too.
7. **Tests** (`IgnoredTests`): undo puts the item back at its index without a scan; stop ignoring re-shows from the last
   scan; one not in the last scan gives the next-scan note; Settings' stop ignoring re-shows too; counts and sidebar rows
   before a scan; a scan result keeps ignored ids out; the undo clears on a new scan and when leaving Clean up.
8. **Tour** (`ScreenshotTour.Ignored.cs`): `cleanup-ignored-undo` (the notice after Always ignore, then Undo checked),
   `sidebar-ignored` / `cleanup-ignored` (sidebar row and page with one item from the last scan and the sample's
   "Chrome profile 3"), stop ignoring checked to re-show without scanning (`cleanup-ignored-back` with the note),
   `cleanup-ignored-empty`, and `sidebar-ignored-not-scanned` (before a scan). Light and dark; the page and the notice in
   high contrast.
9. Docs: `release-notes/NEXT.md` (P25 section), `parity-checklist.md`, `p25-ignored.md` after CI.
