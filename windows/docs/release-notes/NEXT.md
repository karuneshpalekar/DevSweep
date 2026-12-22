# DevSweep for Windows: next release (notes so far)

Collected as milestones land; the release turns this into its version's notes.

## New and changed

- **More caches.** Bun, Corepack, Deno, Prisma engines, Poetry, PDM, pipx, conda packages (with `conda clean`
  shown), pre-commit, Ruby gems, Dart and Flutter's pub cache, Zig, Bazelisk, Terraform providers and kubectl's
  cache. Yarn Berry's cache in your profile joins Yarn's. Each follows the tool's own setting (for example
  `BUN_INSTALL_CACHE_DIR`, `DENO_DIR`, `PUB_CACHE`, `CONDA_PKGS_DIRS`) before its usual folder.
- **AI tool leftovers.** Old builds of Claude Code, cursor-agent (and Cursor's own copy) and the Copilot CLI: the
  build the command uses and the newest other one stay, and a build that is running stays too. When DevSweep can't
  tell which build the command uses, it offers nothing. Also Codex's runtimes, old Codex staging folders (after a
  week) and crash reports (after 30 days), and the browser caches of the Playwright and Chrome DevTools MCP servers,
  Antigravity's browser and Puppeteer's downloaded browsers.
- **Developer app caches** of Postman, Insomnia, MongoDB Compass and GitHub Desktop, only while the app is
  installed. Your collections, connections and repositories are never touched.
- **Idle Android emulators.** An emulator nobody has started for 60 days is listed as one item ("Last used 5 months
  ago"), with the `.ini` that lists it in Device Manager. It goes to the Recycle Bin and is never ticked for you. A
  running emulator is left alone. The Android SDK's download cache is listed too.
- **Old logs.** Logs of the Claude app, JetBrains IDEs and Android Studio older than 30 days.
- **Build folders.** Idle projects now include Swift's `.build`, and `build`, `dist` or `target` folders their
  tool marked as a cache with `CACHEDIR.TAG`.
- **Folders DevSweep never scans.** A new Settings section: add a folder (a client's work, a drive you manage
  yourself) and nothing inside it is listed, measured or cleaned, and Projects doesn't look in it. DevSweep scans
  again after each change. The `devsweep` command line uses the same list.

## Safer removal

- A `build`, `dist`, `target`, `node_modules`, `bin`, `obj` or `out` folder with files tracked by git is part of
  the project, so it is never listed or removed. When git can't say, the folder is left alone.
- Each scan asks once which folders a running program has files open in, and leaves those out with the program's
  name.
- Right before removing, DevSweep checks the item is still about the size you reviewed. If it has grown a lot
  (more than one size step and at least 64 MB), nothing is removed and it asks you to scan again.
- More tool folders are protected as a whole: `.codex`, `.gemini`, `.copilot`, `.cursor`, `.bun`, `.deno`,
  `.yarn`, `.conda`, `.stack`, `.gem`, `.bundle`, `.local\share`, `.local\bin`, the emulators folder and pub's
  cache folder. Only the caches inside them are ever offered.
- Clean commands (such as `bun pm cache rm`) are run from the tool's full path, found on PATH or in
  `.local\bin`, `.bun\bin`, `.deno\bin` or `.cargo\bin`, never from the current folder.
- YamlDotNet 18.1.2 (16.3.0 has a published vulnerability).
