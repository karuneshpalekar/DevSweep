# P25: Ignored, easy to undo

Branch `windows-p25-ignored` (off `main` at 291294f). Plan: `p25-ignored-plan.md`. Windows counterpart of Mac 78b7f79 (Undo for
"Always ignore", the "ignored" link) and cdd8f90 (0.12.1, Ignored in the sidebar). Only `windows/` changed; Health and the CLI were
left alone (P23 works there).

## What changed

- **`ScanViewModel`** keeps the findings it hides (`Hide`, `Unhide`, `Hidden`) with their place in the list, like the Mac's
  `hiddenFindings`. `Show` leaves ids on the saved ignore list out of a result and remembers them, so an item ignored while a scan
  ran stays out and can still come back without a scan. A new `Shown` event fires on every result put on screen.
- **`CleanUpViewModel`**: `Ignore` hides the finding (unticking it) and sets `JustIgnored`; `UndoIgnore`, `DismissUndo`;
  `ShowingIgnored` with `ShowIgnored()` / `ShowCleanup(kind)`; `IgnoredCount`, `IgnoredLinkText`, `IgnoredItems` (`IgnoredRow`:
  title, detail, whether the last scan had it), `StopIgnoring(row)` with `IgnoredNote`. Every change of the saved list
  (Clean up, Settings, Health) goes through `AppSettingsStore.Changed`, and whatever left the list is put back from the last scan at
  once. `IgnoredDetail` describes an id without a finding: the path of a path key, "Health, Security · <path>", "Idle project", the
  key, or "From the <rule> check". The subtitle reads "N items ignored" / "Nothing ignored" on the Ignored page.
- **Undo notice**: a closable informational InfoBar pinned above the selection bar, "<item> will be left out of every scan." with
  **Undo** (named "Undo: show <item> in Clean up again"). It goes away on Undo, the close button, leaving Clean up
  (`MainViewModel.OnCurrentChanged`), opening Ignored, or a new scan. Both ways of ignoring (the row's right-click menu and the
  inspector's "Always ignore this") end here, because the inspector closes on ignore. Review has no ignore action on Windows.
- **Sidebar**: Clean up's rows are always there when Clean up is open: "All" alone before a scan, the kinds after one, then
  **Ignored** with its count (`cleanup:ignored`). The Clean up toast opens the list, not Ignored.
- **Clean up, Ignored**: "Left out of every scan · N items" over a card of rows (eye-off icon, title, detail, **Stop ignoring**), a
  caption on when items come back, the Mac's empty state, and a banner after Stop ignoring ("Postman is back in Clean up." or
  "… will show after the next scan."). No chips, search or selection bar there. The command bar on the list gets the "N ignored"
  link. Like the Mac there is no "Stop ignoring all".
- **Settings, Ignored items** keeps its list (the same saved list); its footer now says Clean up, Ignored has it too and that an
  item comes back at once.
- **Difference from the Mac kept on purpose**: for an item the last scan never had (ignored before it), the Mac starts a scan; Windows
  says it will show after the next scan, as the brief asked, so Stop ignoring never costs a full scan.

## Tests

`tests/DevSweep.App.Tests/IgnoredTests.cs` (in memory, never the real profile): Undo puts the item back at its index with no scan;
Stop ignoring re-shows from the last scan and the note says so; the list and count are there before a scan and one the scan lacks
gives the next-scan note; a scan result keeps ignored ids out and they can come back; Settings' Stop ignoring re-shows too; the undo
goes when leaving Clean up, opening Ignored or scanning again; `IgnoredDetail` for security, path, project, key and bare ids.

## Tour and what the screenshots show

`Shots/ScreenshotTour.Ignored.cs`, in the light and dark walks and the high-contrast pass. It checks the notice is on screen, Undo
restores the exact order without scanning, the sidebar's last Clean up row is Ignored and highlighted, "Stop ignoring Postman" is on
screen, Stop ignoring brings Postman back without a scan, and before a scan the sidebar shows exactly All and Ignored.

| Shot (`windows-screenshots`, `windows-p25-ignored/`) | Seen |
|---|---|
| `light/cleanup-ignored-undo`, `dark/…`, `hc/…` | npm cache gone from the list, Caches down to 9.3 GB in the sidebar; the blue-i notice "npm cache will be left out of every scan." with Undo and a close button, above "Select items to clean…" and Review. "2 ignored" link after Search. In high contrast the notice and its buttons are outlined and readable. |
| `light/cleanup-ignored`, `dark/…`, `hc/…` | Sidebar: Clean up's kinds then "Ignored 2" with the quiet fill (outlined in high contrast). Page: "2 items ignored", "Left out of every scan 2 items", Chrome profile 3 (unused) "Profile 3 · not in the last scan", Postman "~\AppData\Roaming\Postman", each with Stop ignoring, and the caption. |
| `light/cleanup-ignored-back`, `dark/…` | "Postman is back in Clean up." banner, one item left, All back to 19 in the sidebar, Ignored 1. |
| `light/cleanup-ignored-empty`, `dark/…` | "Nothing ignored" subtitle and the empty state with the eye-off icon and the Mac's sentence; Ignored without a count. |
| `light/sidebar-ignored-not-scanned`, `dark/…` | "Not scanned yet" in the free-space card, Clean up without a size, only "All" and "Ignored 1" under it. |
| `misc/nav-minimum` | The extra Ignored row still leaves all six places on screen at the minimum window. |

The note banner in the first `-empty` and `-not-scanned` shots of the first run was left over from Stop ignoring; it now clears when the
list changes again (the last run's shots).

## Not verified

- A real right-click "Always ignore" and a real mouse click on Undo: the tour calls the view model, as for other menus.
- Health's "N ignored" line does not refresh on its own when a security item is brought back from Clean up, Ignored (it updates on
  its next change); Health is P23's area, so it was not touched.
- Clean up's "can be cleaned" total comes from the scan report, so it does not drop when an item is ignored (as before P25).
