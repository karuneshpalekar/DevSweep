# P14: more caches, AI tool leftovers, idle emulators, old logs; more checks before removing (plan)

Mac source: commit `56c0bae`. Branch `windows-p14-more-caches`. Everything below lives in `windows/`.

Locations are named roots resolved in each tool's own order (environment variable, then its config, then its
default), as the existing packs do; new roots are added to `PackLocations`. "Exists" means a Windows rule already
covers it, so it is extended (or left) rather than duplicated: a path belongs to the first rule that claims it.

## Rules: `rules/packs/12-more-caches.yml`

| Mac rule | Windows equivalent | Status |
|---|---|---|
| bun-cache `~/.bun/install/cache` | `{bunCache}`: `BUN_INSTALL_CACHE_DIR`, `BUN_INSTALL\install\cache`, `%USERPROFILE%\.bun\install\cache` | port |
| pnpm-store | exists (`pnpm-store`, `{pnpmStore}`) | exists |
| corepack-cache `~/.cache/node/corepack` | `{corepackHome}`: `COREPACK_HOME`, `%LOCALAPPDATA%\node\corepack` | port |
| yarn-berry-cache | exists (`yarn-cache` includes `%LOCALAPPDATA%\Yarn\Berry\cache`); add `%USERPROFILE%\.yarn\berry\cache` | extend |
| deno-cache | `{denoDir}`: `DENO_DIR`, `%LOCALAPPDATA%\deno` | port |
| js-build-caches (Turbo, Vite outside projects) | n/a: on Windows both keep their caches inside each project (`.turbo`, `node_modules\.vite`), which idle-project cleanup covers | n/a |
| prisma-engines `~/.cache/prisma` | `%USERPROFILE%\.cache\prisma` (Prisma uses the home folder on Windows too) | port |
| uv-cache | exists (`uv-cache`, `{uvCache}`) | exists |
| poetry-cache | `{poetryCache}`: `POETRY_CACHE_DIR`, `%LOCALAPPDATA%\pypoetry\Cache`; only `cache` and `artifacts`, never `virtualenvs` | port |
| pdm-cache | `{pdmCache}`: `PDM_CACHE_DIR`, `%LOCALAPPDATA%\pdm\pdm\Cache`; `http`, `wheels`, `metadata`, `hashes` only | port |
| pipx-cache | `%USERPROFILE%\pipx\.cache`, `%USERPROFILE%\.local\pipx\.cache`, `PIPX_HOME\.cache` | port |
| conda-package-cache | `{condaPkgs}`: first entry of `CONDA_PKGS_DIRS`; `%USERPROFILE%\{miniconda3,anaconda3,miniforge3,mambaforge,micromamba}\pkgs`, `%USERPROFILE%\.conda\pkgs`; `conda clean` shown (conda is a .bat on Windows, never run through a shell) | port |
| python-tool-caches (Ruff, mypy) | n/a: Ruff and mypy keep their caches per project (`.ruff_cache`, `.mypy_cache`) on Windows | n/a |
| pre-commit-cache | `{preCommitHome}`: `PRE_COMMIT_HOME`, `XDG_CACHE_HOME\pre-commit`, `%USERPROFILE%\.cache\pre-commit` | port |
| ruby-gem-caches | `%USERPROFILE%\.gem\ruby\*\cache`, `%USERPROFILE%\.local\share\gem\ruby\*\cache`, `%USERPROFILE%\.bundle\cache` (RubyInstaller's own gems live in `C:\Ruby*`, outside the profile, not offered) | port |
| composer-cache | exists (`composer-cache`, `{composerCache}`) | exists |
| nuget-packages | exists (`nuget-global-packages`, `nuget-http-cache`, `nuget-other-caches`) | exists |
| dart-pub-cache | `{pubCache}`: `PUB_CACHE`, `%LOCALAPPDATA%\Pub\Cache`; `hosted` and `git` only (never `bin`, `global_packages`) | port |
| zig-cache | `{zigCache}`: `ZIG_GLOBAL_CACHE_DIR`, `%LOCALAPPDATA%\zig` | port |
| bazel-cache | `{bazeliskHome}`: `BAZELISK_HOME`, `%LOCALAPPDATA%\bazelisk` (Bazel's output root is outside the profile on Windows, not offered) | port |
| terraform-plugin-cache | `{terraformPluginCache}`: `TF_PLUGIN_CACHE_DIR`, `%APPDATA%\terraform.d\plugin-cache` | port |
| kube-cache | `%USERPROFILE%\.kube\cache` | port |
| mise-cache | n/a for now: mise on Windows can keep its cache and its installed tools under one `%LOCALAPPDATA%\mise` folder, so a cache-only path could not be told safely | n/a |
| asdf-downloads | n/a: asdf does not run on Windows | n/a |

## Rules: `rules/packs/64-ai-tools.yml`

| Mac rule | Windows equivalent | Status |
|---|---|---|
| claude-code-old-versions | `agentVersions`: `%USERPROFILE%\.local\share\claude\versions`, command `%USERPROFILE%\.local\bin\claude.exe` | port |
| cursor-agent-old-versions | `agentVersions`: `%LOCALAPPDATA%\cursor-agent\versions`, `%USERPROFILE%\.local\share\cursor-agent\versions`; commands in `%LOCALAPPDATA%\cursor-agent` and `%USERPROFILE%\.local\bin` | port |
| cursor-agent-worker-old-versions | `agentVersions` inside `%APPDATA%\Cursor\User\globalStorage\anysphere.cursor-agent-worker\agent-cli` | port |
| copilot-cli-old-versions | `agentVersions`: `%USERPROFILE%\.copilot\pkg\*`, command `%USERPROFILE%\.local\bin\copilot.exe` or npm's `copilot.cmd` | port |
| codex-runtimes | `%USERPROFILE%\.cache\codex-runtimes` | port |
| codex-staging (7 days) | `{codexHome}` (`CODEX_HOME`, `%USERPROFILE%\.codex`) `\.tmp\...` staging folders, `olderThanDays: 7` | port |
| codex-crash-reports (30 days) | `%APPDATA%\Codex\Crashpad\{pending,completed}\*`, `%LOCALAPPDATA%\Codex\Crashpad\...` | port |
| playwright-mcp-caches | `%LOCALAPPDATA%\ms-playwright-mcp\mcp-*\Default\{Cache,Code Cache,GPUCache,...}` (Playwright uses LocalAppData on Windows) | port |
| chrome-devtools-mcp-caches | `%USERPROFILE%\.cache\chrome-devtools-mcp\chrome-profile*\...` cache folders only | port |
| antigravity-browser-caches | `%USERPROFILE%\.gemini\antigravity-browser-profile\...` cache folders only | port |
| puppeteer-browsers | `{puppeteerCache}`: `PUPPETEER_CACHE_DIR`, `%USERPROFILE%\.cache\puppeteer` | port |

### `agentVersions` on Windows

Builds are the version-named children (files or folders, an optional `.exe`) of `parents`. The build in use is the
one the first existing `activeLink` leads to:
1. a symbolic link or junction: its target (or a folder above it) is that build;
2. a hard link or a copy: the same file (file ID) or the same bytes as one build;
3. a `.cmd`/`.ps1`/script launcher: exactly one build's path appears in its text.
Anything else (no command, two matches, unreadable) is "can't tell", so nothing is offered. The build in use and the
newest other (`keep: 1`) stay; a build a running process was started from also stays. One item per tool.

## Rules: `rules/packs/66-dev-app-caches.yml` (only while installed: `requireApps`)

| Mac rule | Windows equivalent | Status |
|---|---|---|
| postman-caches | `%APPDATA%\Postman\{Cache,Code Cache,GPUCache}`, `Partitions\*\{...}` | port |
| insomnia-caches | `%APPDATA%\Insomnia\{Cache,Code Cache,GPUCache}` | port |
| tablePlus-caches | n/a: TablePlus for Windows has no cache-only folder (connections and cache share its data folder) | n/a |
| dbeaver-caches | n/a: DBeaver on Windows keeps only its workspace (`%APPDATA%\DBeaverData`), no cache folder | n/a |
| mongodb-compass-caches | `%APPDATA%\MongoDB Compass\{Cache,Code Cache,GPUCache}` | port |
| charles-caches | n/a: Charles for Windows keeps no separate cache folder | n/a |
| proxyman-caches | n/a: Mac-only path (`com.proxyman.NSProxy`) | n/a |
| github-desktop-caches | `%APPDATA%\GitHub Desktop\{Cache,Code Cache,GPUCache}` (Squirrel's `packages` are needed for updates, not offered) | port |

## Rules: Android, logs, projects

| Mac rule | Windows equivalent | Status |
|---|---|---|
| android-emulators (60 days, one item each) | detector `androidEmulators` over `{androidAvd}`: `NAME.avd` + `NAME.ini`, skipped while `*.lock` is inside | port |
| android-cache `~/.android/cache` | `%USERPROFILE%\.android\cache` (`ANDROID_USER_HOME\cache`) | port |
| dev-tool-logs (30 days): Claude, CoreSimulator, JetBrains | `%APPDATA%\Claude\logs\*` (+ Store build), `%LOCALAPPDATA%\JetBrains\*\log\*`, `%LOCALAPPDATA%\Google\AndroidStudio*\log\*`, JetBrains `java_error_in_*.log` / `jbr_err_pid*.log` in the profile; CoreSimulator n/a (no iOS Simulator on Windows) | port |
| old-crash-reports (DiagnosticReports) | exists: `crash-dumps` (7 days) and `error-reports-user` / `-machine` cover Windows' crash reports | exists |
| stale-build-output: `target`, `.build`, `build`/`dist` with CACHEDIR.TAG | `stale-project-artifacts` already has `target` (Rust, Maven), `build` (Gradle), `dist` (bundlers); add `.build` (Swift, `Package.swift`) and `build`/`dist`/`target` marked with `CACHEDIR.TAG` in any project | extend |

## Detectors and engine

| Mac change | Windows | Status |
|---|---|---|
| `olderThanDays` for `paths` | exists (`PathsDetector`) | exists |
| `agentVersions` | `Packs/Detectors/AgentVersionsDetector.cs` (see above) | port |
| `androidEmulators` | `Packs/Detectors/AndroidEmulatorsDetector.cs` | port |
| One `lsof` snapshot per scan leaves out paths a program has open | `Scanning/OpenFilesCheck.cs`: one Restart Manager session over a bounded sample of every item's files (top folders first, at most 1,000 files per path, 20,000 in all, 4 seconds); only when it names a program are paths asked about one by one, in the time left. Ignores DevSweep, the search indexer and Defender. A path in use is left out with a check naming the program; an item with every path in use stays, with a warning, and the cleaner refuses it while the files are open. Off in tests unless a fake is given. | port |
| `lsof +D` again before removal | exists: the cleaner checks Restart Manager for every file of each path before removing | exists |
| Right before removal: still there, no link out of home, not far bigger than scanned | still there and links: exist (guard: missing is skipped; no junction or link anywhere on the way); new: size class check (each doubling is a class; one class up is fine, more is refused, and only when 64 MB or more bigger) against the part's or item's reviewed size when that size was exact | port |
| Build folders with git-tracked files never listed or removed | `Safety/GitTracked.cs` (`git ls-files -z -- <folder>` from its parent, 15 s): `staleProjectArtifacts` leaves out such folders, with a check; the cleaner refuses them. When git isn't installed but the folder is in a repository, it isn't listed. Applies to `node_modules`, `target`, `build`, `dist`, `.build`, `bin`, `obj`, `out` | port |
| Folders DevSweep never scans (Settings) | `Core/Settings/ExcludedFolders.cs`, saved in `%LOCALAPPDATA%\DevSweep\excluded-folders.json` so the CLI honours it: dropped from every rule's items, never walked by idle projects or Projects, refused by the cleaner. Settings, Folders gets a "Folders DevSweep never scans" list (Add folder, Remove). | port |
| More tool folders protected as a whole | add `.codex`, `.gemini`, `.copilot`, `.cursor`, `.bun`, `.deno`, `.yarn`, `.conda`, `.m2\repository`, `.stack`, `.local\share`, `.local\share\claude`, `.local\bin`, `.android\avd`, `.gem`, `.bundle`, `pipx`; `%LOCALAPPDATA%\Pub\Cache`, `%APPDATA%\terraform.d` | port |
| Tools in `~/.local/bin`, `~/.bun/bin`, `~/.deno/bin`, `~/.cargo/bin` found for clean commands | the cleaner resolves a command's program to a full path from PATH, then those folders (`.exe`), instead of letting Windows search the current folder | port |

## Tests

- Unit: rule-id list (a separate block for P14 ids), pack parsing, the size class rule, version-name parsing.
- Accuracy (real NTFS fake trees): each new `paths` rule in `PackPathRuleTests`; dev app caches only while installed;
  `agentVersions` (symlink when allowed, hard link, copy, `.cmd` text, can't tell, running build kept); emulators (old,
  recent, locked, ini removed with it); logs older than 30 days only; build folders: tracked files never listed,
  CACHEDIR.TAG, `.build`; open files: a held file leaves its path out; cleaner refuses grown, tracked and excluded items;
  excluded folders in scans and idle projects.
- App: Settings excluded-folders list, sample data with an old Claude Code build and an idle emulator; screenshots.

## Release notes

`windows/docs/release-notes/NEXT.md`.
