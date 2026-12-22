# DevSweep for Windows: next release (draft)

Draft notes for the next Windows release. Each milestone adds its own section; rename to `<version>.md` when releasing.

## "Always ignore" is easy to undo (P25)

- **Undo.** Right after you choose Always ignore (from an item's right-click menu or its details), Clean up shows "<item> will be
  left out of every scan." with an **Undo** button. Undo puts the item back exactly where it was.
- **Ignored, under Clean up in the sidebar.** It shows how many items are ignored, even before your first scan. The page lists
  them by name, with where each one is, and a **Stop ignoring** button for each. Clean up also has a small "N ignored" link that
  opens it.
- **Bringing an item back shows it at once.** If the last scan found it, it's back in Clean up right away, without scanning
  again. If the last scan didn't have it, DevSweep says it will show after the next scan.
- Settings, Ignored items still lists the same items, and stopping there brings them back at once too.
