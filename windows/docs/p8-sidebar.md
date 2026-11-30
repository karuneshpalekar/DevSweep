# P8: a Mac-style sidebar

Branch `windows-p8-sidebar` (cut from `windows` at b263360). Spec: `p8-sidebar-and-loading-plan.md`, section P8 (decisions D1 and D3).
Written from the CI screenshots on branch `windows-screenshots` (`windows-p8-sidebar/{light,dark,hc,misc}/`) compared with the Mac's
`docs/screenshots/projects-light.png`.

## What changed

- **WinUI's `NavigationView` is gone**, with all its workarounds (the fixed `PaneReserved` room, the folding footer, the separate
  "PROJECTS" group of section rows far below the places, the built-in Settings item, `SyncSelection` retries).
- **`Views/Sidebar.cs`**: DevSweep's own sidebar, a 250 px column beside the page, in one `ScrollViewer`: the free-space card
  (`SidebarView.Header`), the list, then the update card, "NEEDS YOUR ATTENTION" and the status line (`SidebarView.Footer`). The footer
  sits at the bottom of a tall window (as on the Mac) and the whole column scrolls on a short one.
- **The list**: Home, Clean up (size), Projects (count), Health (count), History, Settings, only the places in `MainViewModel.Places`.
  Rows are 32 px (`Design/SidebarRow.cs`): Segoe Fluent icon, title, right-aligned badge.
- **Selected row**: rounded accent fill, text, icon and badge in the on-accent colour. Theme brushes `DsNavSelectedFill` /
  `DsNavSelectedText`: light `SystemAccentColorDark1` + white, dark `SystemAccentColorLight2` + black (Fluent's on-accent text in dark),
  high contrast `SystemColorHighlight` + `SystemColorHighlightText`.
- **Sliding highlight**: one accent `Border` behind the rows slides to the new row with `Motion.Run(SlideMs, Ease.Spring)`. Once it lands,
  the row paints the fill itself and the slider hides, so text and fill always sit in one branch of the tree (the contrast check walks
  up the tree; a sibling slider would read as white on grey). With motion off (screenshots, Windows animation effects off) it jumps.
- **Sub-rows directly under the open section**, indented 12 px, 26 px tall, from `SidebarSubRows.For`: Clean up's kinds with sizes
  (after a scan), Projects' and Health's tabs with counts. The selected sub-row has a quiet `SubtleFillColorSecondary` fill (plus the
  highlight border in high contrast) that also slides.
- **Changing section is the Mac's `go(to:)`**: the old section's rows close (height and opacity, `SwapMs`), then the highlight slides,
  and the new section's rows open. The page itself changes at once; the sidebar follows `MainViewModel.Current` whatever changed it
  (a click, a toast, the tray, a deep link).
- **Hover and pressed** fills ease (`Motion.SmoothFill`). **Keyboard**: the list is one Tab stop (`TabFocusNavigation = Once`), Up and
  Down move through the rows on screen (sub-rows included), Enter or Space opens. Every row has an automation name; the badge is its
  help text and the selected row has the item status "Selected".
- **Title bar**: a sidebar toggle (E700) left of the logo hides and shows the sidebar. Under 800 px of window width the sidebar starts
  hidden and opens over the page (a click outside, Esc, or picking a place closes it). The toggle and the theme button are now marked as
  pass-through regions of the title bar (`InputNonClientPointerSource`), so they take real mouse clicks inside the drag area.
- **Test hooks** keep their names: `VerifyNavigation` (every row laid out, inside the window, not scrolled out of the sidebar; with the
  sidebar hidden on purpose, the toggle must be on screen), `SelectPlaceAsync` (invokes the row like a click), `IsSelected`,
  `DescribeNavigation`, `DescribeSelection`, `SubRowTags`, `SetPaneOpen` / `PaneOpen`, `TraceNavigation`. New: `HighlightedPlace`,
  `HighlightedSubRow`, `SidebarRowBounds`, `ClickSidebarButton`, `AllowSmallWindow`. The workflow's needles did not need to change.
- **Tour**: `SidebarSubRowsAsync` checks that Clean up's kinds and Health's tabs sit between their section's bottom and the next place's
  top and are indented, and that the accent has landed on the current row; every `GoAsync` checks the accent is on the new row. New shot
  `sidebar-cleanup`. New `SidebarMotionAsync` (motion forced on): Clean up to Health closes, slides and opens, then the tab highlight
  slides, and everything settles on the right rows. New `NarrowSidebarAsync`: the tour lowers the window minimum, resizes to 760 px and
  checks hidden at first, the toggle opens it over the page, picking a place closes it (shots `misc/sidebar-closed-narrow`,
  `misc/sidebar-overlay-narrow`). `home-wide` and `sidebar-compact` now hide and show the sidebar with the title bar toggle.
- Removed: `SidebarView.ItemContent` and `FoldableFooter`, `SidebarSubRows.Content`, the `DsSubRow*` styles.

## What the screenshots show

| Shot | Seen |
|---|---|
| `light/sidebar-cleanup`, `dark/sidebar-cleanup` | Clean up in the accent row with "56.9 GB" in white (black on the light accent in dark); its 7 kinds directly under it, indented, "All" with the grey fill, sizes on the right; Projects, Health, History, Settings follow right below. Same structure as the Mac's Projects shot. |
| `hc/cleanup` | Clean up in the system highlight (cyan) with black text; "All" outlined; all text readable. |
| `light/projects-projects` | Projects selected, its four tabs (Projects 11, Cleanup 6, Accounts 2, Activity) under it: the Mac's layout. Update card and two attention cards at the bottom. |
| `dark/health-tools`, `hc/health-tools` | Health selected with Tools and versions / Security / Ports under it; footer with the status line "Last scan just now · next Monday, 9:00" at the bottom. |
| `light/home` | Home selected, no sub-rows, the update card, attention cards and status line pinned at the bottom of the column, like the Mac. |
| `light/home-wide` | Sidebar hidden by the toggle; the page takes the full width. |
| `misc/nav-minimum` (1000 x 680) | Clean up open with its kinds; all six places on screen without scrolling (Settings ends at y=545 of 680); the footer scrolls below. |
| `misc/sidebar-overlay-narrow` (744 px) | The sidebar over the page with its right edge line; `sidebar-closed-narrow` shows the page alone with the toggle. |

Contrast: 30,970 texts and icons checked over every shot in light, dark and high contrast, 0 offenders (the accent rows included).

Differences from the Mac kept on purpose: Windows title bar (toggle, logo, title, theme button, caption buttons) instead of traffic lights;
Fluent's black on-accent text in dark mode; Segoe Fluent icons.

## Not verified

- Real mouse clicks on the title bar buttons (the pass-through regions): the tour and smoke invoke them through UI Automation, which does
  not go through non-client hit testing.
- The animations as a person sees them: the tour checks that they start and settle on the right rows (`sidebar motion: ok`), not how
  smooth they look; no video.
- Keyboard: Up/Down and the single Tab stop are written but not driven by key presses in CI.
- A screen reader announcing "Selected" (item status) was not tried.
- The narrow overlay has no drop shadow; it is separated from the page by a 1 px line only.
