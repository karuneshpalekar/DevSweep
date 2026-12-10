# Plan: a Mac-like sidebar (P8) and proper loading states (P9)

Status: **P8 and P9 merged 2026-11-30.** Approved 2026-11-30: D1 custom Mac-style sidebar, D2 loading like the Mac, D3 sidebar toggle (recommended)**. From the user's report with a photo of 0.2.0 on their PC:
"This sidebar is totally weird, nothing like Mac", "the loaders are ugly", "Clean up's loader shows a checklist;
it should be a proper one".

Reference: the Mac app (`App/Views/ContentView.swift` `SidebarView`, `Components.swift` `NotScannedView`,
`HomeView.swift`) and `docs/screenshots/projects-light.png`.

## P8. Sidebar (issue 1)

### What's wrong today
- It is WinUI's `NavigationView` dressed up. Its list of places has a fixed height, so the section rows had to
  move to a separate "PROJECTS" group far below the places, with a big empty gap above it (the photo).
- Selection is a faint grey fill with a thin left bar; the Mac uses a solid accent row with white text.
- Spacing is large (40 px rows, wide gaps); the Mac's is compact (30 px rows, 26 px sub-rows).
- Settings and History sit apart at the bottom; on the Mac they are in the same list.

### What the Mac sidebar is (the target)
1. Free-space card at the top (number, bar with the cleanable part, "17.09 GB can be cleaned").
2. One list: Home, Clean up (size), Projects (count), Health (count), History, Settings. 30 px rows, icon + title
   + right-aligned badge.
3. The selected row: rounded accent fill, white text and icon, badge in white. It **slides** to the next row (spring).
4. The open section's sub-rows sit **directly under it**, indented: Clean up's kinds with sizes, Projects' and
   Health's tabs with counts. The selected sub-row has a quiet grey fill that also slides. Moving to another
   section closes the old rows first, then the highlight slides and the new rows open.
5. At the bottom: the update card, "NEEDS YOUR ATTENTION" with two cards, and "Last scan … · next …".
6. Everything scrolls in one column if the window is short; nothing is ever pushed out of sight permanently.

### How
- Replace `NavigationView` with DevSweep's own `Sidebar` control (C#-built like the other views): a fixed-width
  column (about 250 px) beside the page, a `ScrollViewer` holding the card, the list and the footer.
- Rows built on one `SidebarRow` element: hover and pressed fills that ease (`Motion.SmoothFill`), keyboard focus,
  automation names, Up/Down arrow keys move through the list, Enter opens.
- Selection highlight: one accent `Border` per level that slides between rows with `Motion` (spring, 350 ms) and
  jumps when Windows animation effects are off.
- Sub-rows open and close by animating their height and opacity (200 ms), closing first as on the Mac.
- A sidebar toggle button in the title bar hides and shows the sidebar (the Mac's ⌘-style toggle); below about
  800 px wide the sidebar starts hidden and opens over the page.
- Keep `MainViewModel.Go`, the tray, toasts and `features.json` modules working: the sidebar only shows the places
  that are on.
- Tests and the tour: replace the NavigationView checks (`VerifyNavigation`, `SelectPlaceAsync`, `IsSelected`) with
  the same checks on the new sidebar (every place on screen at the minimum window, Settings reachable, selection
  follows `Go`), plus: sub-rows sit under their section, the highlight is on the current row, keyboard navigation,
  high contrast (accent row uses the system highlight colours).
- Branch `windows-p8-sidebar`, one subagent.

## P9. Loading states (issue 2)

### What's wrong today
- Projects, Health and parts of Clean up show **skeleton bars**: big grey stripes (the photo), which read as broken.
- Clean up while scanning shows a **checklist of every check** with its state. The Mac never shows that list
  while scanning.

### What the Mac does (the target)
- First scan, nothing to show yet: a centred large spinner, "Scanning…", and one status line naming what runs
  ("Checking 22 of 60 · Large files, Docker", then "Measuring sizes · 14 of 16 · Chrome cache").
- Scanning again with results on screen: the results stay; the subtitle says "· scanning again" with a small
  spinner. No list of checks.
- A check that takes long: a calm hint under the status ("Still on Docker after 25 s. Big folders take a while.").
- Other places loading for the first time (Projects "Looking…", Health "Checking…"): a centred small spinner and
  one line saying what it's doing; no stripes.

### How
- One shared `LoadingState` component (ring + title + one status line + optional hint), used by Clean up, Home,
  Projects, Health and History where they load for the first time.
- Clean up: remove the per-check list from the scanning view (the per-check results stay in Settings,
  Troubleshooting, Copy scan report). Keep the progress bar? No: the Mac has none; the status line counts instead.
- Refresh with content on screen: keep the content, small ring in the page header subtitle.
- Remove the skeleton styles and their uses.
- Tour shots for each loading state (first scan, scanning again, Projects looking, Health checking, slow-check
  hint) in light, dark and high contrast; the contrast check covers them.
- Branch `windows-p9-loading`, one subagent, in parallel with P8 (different files; both touch the screenshot tour,
  so P9 merges second and rebases if needed).

## Decisions

- **D1.** Replace WinUI's navigation with a custom Mac-style sidebar (recommended) — the only way to get sub-rows
  under their section, the accent row and the sliding highlight.
- **D2.** Loading like the Mac: centred spinner and one status line, no checklist, no skeleton stripes
  (recommended).
- **D3.** Narrow windows: sidebar toggle in the title bar; below about 800 px it starts hidden (recommended).
