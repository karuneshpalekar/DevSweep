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

### Phase 2: Windows OS services (needs a Windows machine or CI)
- `ScanContext`: running programs from `tasklist` (names and command lines from `Get-CimInstance Win32_Process`), instead of `NSWorkspace` and `ps`.
- `Shell`: find tools on `PATH` with `PATHEXT` (`npm.cmd`, `pnpm.cmd`), and run `.cmd`/`.bat` through `cmd /c`.
- **Files in use:** Windows locks open files, so right before removal DevSweep renames the folder to a temporary name. If the rename fails, something has it open, and nothing is touched. If it works, DevSweep removes the renamed folder. This replaces `lsof`.
- **Recycle Bin:** move items with `SHFileOperation`/`IFileOperation` (`FOF_ALLOWUNDO`). History needs the item's place in the Recycle Bin to restore it (see Open questions).
- **Disk space** from `GetDiskFreeSpaceEx`. Drop `CoreServices`/Spotlight on Windows; "last opened" uses file dates there.
- Point the Android system-image and JDK detectors at Windows locations (`~/AppData/Local/Android/Sdk/system-images`, `~/.jdks`). Make editor workspace storage read Windows `file:///c%3A/...` URIs, then add Windows rules for both.
- Chromium browser caches (Chrome, Edge, Brave) sit inside each profile on Windows (`User Data/<profile>/Cache`). `browserProfileCaches` needs a mode for that.
- Guard the macOS-only detectors with `#if os(macOS)`: simulators, Time Machine, iOS backups, launchd, orphaned app data and the macOS ports scanner.
- **CI:** a GitHub Actions job on `windows-latest` that installs Swift, builds the core and CLI, and runs `swift test`.

### Phase 3: Windows CLI release
- `devsweep scan --explain/--json`, `history` and `restore` on Windows, released as a zip with `devsweep.exe` and the Swift runtime DLLs (later `winget` and `scoop` manifests).
- Run it on real Windows 10 and 11 machines with real tool installs. Check every path in the `win-*` packs and correct any that are wrong.

### Phase 4: Windows app
- A desktop app built on the CLI's JSON or on the core: scan, explain, review, clean, history and the Settings lists (project folders, folders DevSweep never scans, ignored items).
- An installer (MSIX or Inno Setup), signing, and update checks against GitHub releases.

### Phase 5: Windows-only extras (later)
- Windows Update cleanup, `WinSxS`, Delivery Optimization and hibernation files. These need admin rights, so the app would show the commands (`manual` actions), as macOS does today.
- WSL distro disks (`ext4.vhdx`) and Docker Desktop's disk image: show their size and give `wsl --manage --set-sparse`/`Optimize-VHD` instructions.
- Visual Studio caches (ComponentModelCache, symbol cache), the old Xamarin/MAUI SDK and NuGet fallback folders.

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
