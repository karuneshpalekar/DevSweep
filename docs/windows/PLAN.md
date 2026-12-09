# DevSweep for Windows: plan

Goal: the same promise on Windows. DevSweep finds what's safe to clean on a developer's PC, explains each item, and only removes what the user picks. The Mac app stays as it is.

## Approach

- **One core, two platforms.** `DevSweepCore` is Swift, and Swift runs on Windows. The rules, detectors, safety checks, history and the `devsweep` CLI stay shared. Only the parts that talk to the operating system are split by platform: running programs, installed apps, Trash, files in use and disk space.
- **Rules say where they apply.** A rule gets `platforms: [windows]` (or `[macOS, windows]`). Rules without it stay macOS-only, so no existing rule changes. Windows rules live in their own packs, `Rules/win-*.yml`.
- **Windows paths in rules** are written from the home folder, for example `~/AppData/Local/npm-cache` or `~/AppData/Roaming/Code/Cache`. `%LOCALAPPDATA%` and `%APPDATA%` are those folders unless someone moved them, which is rare.
- **The GUI is a separate decision** (see Open questions). Phases 1–3 make the core and CLI work on Windows. Any GUI can then use `devsweep scan --json` or link the core.

## Phases

### Phase 1: platform-aware core (started; testable on Linux)
- [x] `Platform` (`macOS`, `windows`) and `platforms` on rules. The loader and scanner only use rules for the current platform.
- [x] Portable wildcard matching instead of `fnmatch`, which Windows doesn't have. Case-insensitive on Windows.
- [x] `requireApps` on Windows names install locations (paths or globs), because Windows has no `.app` bundles.
- [x] A Windows protected-folder list (AppData roots, Documents, OneDrive, `source/repos`, credential folders…). Comparison ignores case and `\` versus `/`.
- [x] First Windows rule packs: package and language caches, IDE and AI editor caches, JetBrains and Android Studio old versions, the Android SDK, emulators, developer app caches, AI tool leftovers, crash dumps, old temp files and idle project dependencies.
- [x] Tests that run the Windows rules against a fake `C:\Users\me` built in a temp folder.
- [x] A path inside a folder another rule already claimed is no longer counted twice. The Windows packs exposed this: a JetBrains `log` folder sat inside an old version's folder.

### Phase 2: Windows OS services (done; Windows CI green)
- [x] Running programs and their command lines come from `Win32_Process` (one PowerShell call). `NSWorkspace` and `ps` are only used on macOS.
- [x] `Shell` finds tools on `PATH` with `PATHEXT` (`npm.cmd`, `pnpm.cmd`), and runs `.cmd`/`.bat` through `cmd /c`.
- [x] **Files in use:** right before removal, DevSweep renames the item to a hidden temporary name. Windows refuses that while a program has a file in it open, so nothing is touched then. If the removal fails, the item gets its name back.
- [x] **Recycle Bin:** items move there with `SHFileOperationW` (undo allowed). DevSweep then reads the `$I` records to find the `$R` item, so History can restore it. Restoring also removes the `$I` record.
- [x] **Disk space** from `GetDiskFreeSpaceExW`. Spotlight, `launchctl`, `opendir` and `kill` are macOS/POSIX-only; Windows uses file dates, `taskkill` and plain folder listing.
- [x] Android SDK, AVD configs (backslash paths), JDKs (`~/.jdks`, Program Files) and editor workspace data on Windows.
- [x] Chromium caches inside each profile (`User Data/<profile>/Cache`): Chrome, Edge and Brave.
- [x] App data lives in `%LOCALAPPDATA%\DevSweep` on Windows.
- [x] **CI:** Linux, macOS (core tests and the Mac app build) and Windows (Swift 6.2: build, test, read-only scan).

### Phase 3: Windows CLI (done, not published)
- [x] Commands a front end needs: `scan --json-full`, `apply-plan --confirm` (a reviewed plan as JSON), `history --json`, ignored items, folders never scanned and project folders.
- [x] `scripts/package-windows.ps1`: a release build zipped with its rule packs and the Swift runtime, smoke-tested with Swift removed from `PATH`. CI uploads it as an artifact.
- [ ] Run it on real Windows 10 and 11 machines with real tool installs. Check every path in the `win-*` packs and correct any that are wrong. (Needs a person with a PC.)
- [x] Releases: Windows ships in the same release as the Mac app, at the same version. **Actions → Release → Run workflow** with a version builds the Mac `.dmg` (ad-hoc signed, as `release.sh` does without a certificate) and the Windows installer and zips, and publishes them together, each with a `.sha256`. `scripts/release.sh` still works too: CI then attaches the Windows files to the release it publishes.
- [ ] `winget` and `scoop` manifests.

### Phase 4: Windows app (done, not published)
- [x] WinUI 3, unpackaged and self-contained (`Windows/DevSweep.App`): Home, Clean up (grouped by risk, explanations, pieces, action choice, always ignore), Review, History with restore, and Settings (project folders, folders never scanned, ignored items, update check).
- [x] Everything goes through `devsweep.exe`, shipped in the app's `cli` folder (`DevSweep.exe` and `devsweep.exe` would clash). The app sends each finding back exactly as the CLI printed it. The core checks everything again before it touches anything.
- [x] The logic is in `DevSweep.Shared`, tested with xUnit against real CLI output. The Swift side accepting the app's plan format was checked end to end on fake files.
- [x] A per-user Inno Setup installer (no admin rights), built in CI.
- [ ] Code signing (needs a certificate), an app icon, and screenshots on a real PC.

### Phase 5: Windows-only extras (done)
- [x] Visual Studio component and symbol caches, and settings of older Visual Studio versions.
- [x] WSL and Docker Desktop disks, the hibernation file and Windows Update downloads. These are shown with what they are and the commands to run. DevSweep never removes them itself.
- [ ] Later: Delivery Optimization (needs admin to even measure), Xamarin/MAUI leftovers and NuGet fallback folders. Their paths need confirming first.

## Safety on Windows

All the macOS rules carry over:
- only inside the user's home folder
- protected folders are refused
- git-tracked build folders are never removed
- anything in use is skipped
- every item is checked again right before removal
- Trash (Recycle Bin) first for anything that might matter
- folders the user excludes are never scanned

Windows adds two:
- paths are compared without regard to case or slash direction
- items are tested by renaming them before removal, which catches open files without needing `lsof`

## Open questions for the maintainer

1. **What to build the GUI with.**
   - (a) **C#/WinUI 3** using `devsweep --json`. Native look; the UI code is written twice.
   - (b) **Swift with WinUI bindings** (swift-winrt). One language, but young tooling.
   - (c) **Tauri** with a web UI over the CLI. Fast to build; can also replace the Mac UI later.

   I'd go with (a). It looks right on Windows, and the shared core and JSON keep the behaviour identical.
2. **Recycle Bin or DevSweep's own holding folder.** The Recycle Bin is what people expect, but History can only restore an item if DevSweep records where the Recycle Bin put it. That works with `IFileOperation` but needs care. A holding folder is simpler, but people would have to learn it exists.
3. **Admin-only cleanups (Phase 5):** leave them out entirely, or show the commands as macOS does for system folders?

## Paths still to confirm on a real Windows install

prisma engines, pipx cache, mise cache, Codex runtimes, Playwright MCP profiles, TablePlus, DBeaver, Charles and Proxyman caches, and how the Claude Code native installer links `claude.exe` to its versions. They aren't in the Phase 1 packs. Where a rule can't tell (as with Claude Code), it offers nothing.
