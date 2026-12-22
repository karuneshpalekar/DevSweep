# DevSweep for Windows: next release (draft)

Draft notes for the next Windows release. Each milestone adds its own section; rename to `<version>.md` when releasing.

## What AI coding tools leave behind (P15)

- **Antigravity conversations for projects you deleted.** Antigravity 2 keeps every agent conversation (its transcript,
  plans and notes) after the project's folder is gone. DevSweep lists them by project, with how many conversations each
  has and when you last used it, and also removes the project from Antigravity's list. Projects you still have but
  haven't worked on in 90 days are listed too, unticked until you choose them in Review. Each project is one choice in
  Review that covers all its conversations' files. Conversations on remote machines, or not tied to any folder, are
  never touched. DevSweep reads Antigravity's conversation list from a copy, so the app's own database is never opened.
  Antigravity has to be quit first.
- **Claude Code chat history for projects you deleted.** Claude Code keeps every session after its project's folder is
  gone. DevSweep lists them by project, with how many sessions each has. Projects you still have but haven't used Claude
  Code on in 90 days are listed too, unticked. Only session files are offered, and only when the folder recorded inside
  a session matches where it is saved: Claude Code's memory for a project and your settings are never touched, and
  DevSweep refuses to remove anything else in `%USERPROFILE%\.claude\projects` whatever a rule says. A project used in
  the last day, or on a drive that isn't connected, is left alone.
- **Agent worktrees.** The extra copies of a project Claude Code makes in `.claude\worktrees` are listed once they've sat
  for two weeks, and only if removing them loses nothing: a worktree with uncommitted files, untracked files, commits
  that aren't on a remote, or that git has locked is left out, and DevSweep checks again with git right before removing
  one.
- **The Claude app's virtual machine** is shown with its size when it's over 2 GB, so you know where the space went.
  DevSweep never removes it; the only action is Show in File Explorer.

## Guided PostgreSQL upgrade (P17)

- Health shows a guided upgrade in the PostgreSQL panel when the PostgreSQL you run (from the EDB installer, winget or
  Chocolatey) is out of support or close to it, as the Mac app does. It upgrades to the newest supported major in six
  stages: prepare the window, back up everything with pg_dumpall and count the rows of every table, install the new
  major next to the old one on another port, restore the backup and compare the row counts, switch services and ports,
  and later remove the old version. The old data folder and the backup are always kept.
- Each stage has its commands, a Copy button and what to check before going on. DevSweep never runs them: you paste
  them into PowerShell opened as administrator. The password is typed into that window and never saved.
- DevSweep now reads each PostgreSQL server's Windows service, port and superuser (from the installer's registry
  records, else the data folder's configuration).
- Scoop's PostgreSQL (no Windows service) gets a short note on how to upgrade instead.
- `devsweep runtimes` prints the stages and refuses to open or script a guided step.

## More caches, AI tool leftovers, idle emulators, old logs; safer removal (P14)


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

### Safer removal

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
