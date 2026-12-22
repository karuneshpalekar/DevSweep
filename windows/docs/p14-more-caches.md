# P14: more caches, AI tool leftovers, idle emulators, old logs; more checks before removing (done)

Plan: [p14-more-caches-plan.md](p14-more-caches-plan.md). Mac source: commit `56c0bae`.
Branch `windows-p14-more-caches` (not merged into `windows` or `main`). Release notes: [release-notes/NEXT.md](release-notes/NEXT.md).

## What changed

**Rule packs.**
- `rules/packs/12-more-caches.yml` (15 rules): bun, corepack, deno, prisma, poetry (`cache`, `artifacts` only), pdm,
  pipx, conda packages (`conda clean` shown), pre-commit, Ruby gems, Dart/Flutter pub (`hosted`, `git` only), zig,
  bazelisk, Terraform providers, kubectl cache. Yarn's rule also covers `%USERPROFILE%\.yarn\berry\cache`.
- `rules/packs/64-ai-tools.yml` (12 rules): old Claude Code, cursor-agent (and Cursor's worker copy) and Copilot CLI
  builds (`agentVersions`); Codex runtimes, staging (7 days) and crash reports (30 days); Playwright MCP, Chrome
  DevTools MCP and Antigravity browser caches; Puppeteer browsers.
- `rules/packs/66-dev-app-caches.yml`: Postman, Insomnia, MongoDB Compass, GitHub Desktop caches, only while installed.
- `rules/packs/40-android.yml`: `android-emulators` (60 days, Recycle Bin, never ticked) and `android-cache`.
- `rules/packs/85-logs.yml`: `dev-tool-logs` (Claude app incl. the Store build, JetBrains, Android Studio; 30 days).
- `rules/70-projects.yml`: idle projects also look at `.build`.
- New named roots in `PackLocations`, each env var first: `bunCache`, `corepackHome`, `denoDir`, `poetryCache`,
  `pdmCache`, `pipxHome`, `condaPkgs` (first entry of `CONDA_PKGS_DIRS`), `preCommitHome`, `pubCache`, `zigCache`,
  `bazeliskHome`, `terraformPluginCache`, `codexHome`, `puppeteerCache`, `androidUserHome`.

**Detectors.**
- `agentVersions` (`Packs/Detectors/AgentVersionsDetector.cs`): the build in use is found from the command (link
  target, same file ID, same bytes, or the one build a `.cmd`/`.ps1` launcher names); it and the newest other stay,
  as does a build a running process was started from (`IRunningProcesses.ExecutablePaths`). Can't tell: nothing
  offered, with a note.
- `androidEmulators` (`Packs/Detectors/AndroidEmulatorsDetector.cs`): one item per `NAME.avd` + its `.ini`, age from
  the newest file, skipped while `*.lock` entries are inside; "Last used 5 months ago", API level from `config.ini`.
- `staleProjectArtifacts`: Swift `.build` (with `Package.swift`) and `build`/`dist`/`target` with a `CACHEDIR.TAG` in
  any project; the same folder is never offered twice by two kinds.

**Safety.**
- `Safety/GitTracked.cs`: `git ls-files -z -- <name>` from the parent (read-only, 15 s). Build folders with tracked
  files are left out of idle projects (with a note) and refused by the cleaner; when git can't answer for a folder in a
  repository, the folder is left alone. A stray `.git` git doesn't accept counts as no repository.
- `Scanning/OpenFilesCheck.cs`: one Restart Manager session per scan over a sample of every item's files (1,000 per
  path, 20,000 in all, half of 4 s to collect); paths are asked one by one only when some program holds a file.
  A busy path is left out with "Left out … : X has files open in it."; an item whose every path is busy stays, with a
  warning. Only items DevSweep removes itself (Delete or Recycle Bin, not administrator items) are asked about: with
  the .NET SDKs included, the M7 kit saw their files grow on disk right after the scan (Windows opening and scanning
  thousands of Program Files files), so installs removed by their uninstaller are left to it. App and CLI scans use
  the check; tests don't unless they ask.
- Cleaner, right before removing: excluded folders (an item in one or holding one), git-tracked build folders, and a
  size check (refused when it grew by 64 MB or more and by more than one size class, a class being a doubling above
  1 MB), against each part's reviewed size, or the item's.
- Clean commands run from the tool's full path (PATH, then `.local\bin`, `.bun\bin`, `.deno\bin`, `.cargo\bin`).
- More protected folders: `.codex`, `.gemini`, `.copilot`, `.cursor`, `.bun`, `.deno`, `.yarn`, `.conda`, `.stack`,
  `.gem`, `.bundle`, `.local\share`, `.local\share\claude`, `.local\bin`, `.android\avd`, `%LOCALAPPDATA%\Pub\Cache`.

**Folders DevSweep never scans.** `Safety/ExcludedFolders.cs`, saved as `%LOCALAPPDATA%\DevSweep\excluded-folders.json`
and read by the engine, Projects and the CLI. Excluded paths are dropped from every rule's items (also an item that
holds an excluded folder), never walked by idle projects or Projects' search, and refused by the cleaner. Settings has
the section "Folders DevSweep never scans" (Add folder…, a remove button per folder); each change starts a rescan of
Clean up and Projects. Tour shot `settings-excluded`.

**App.** Sample data has old Claude Code builds and an idle emulator; Settings search finds the new section.

**Build.** YamlDotNet 18.1.2 (NuGet audit flags 16.3.0, GHSA-r5w3-c3gf-w53h), the same change as on P15.

## Mapping (Mac 56c0bae → Windows)

| Area | Ported | n/a on Windows |
|---|---|---|
| 12-more-caches | bun, corepack, yarn berry (extended), deno, prisma, poetry, pdm, pipx, conda, pre-commit, ruby gems, dart pub, zig, bazel(isk), terraform, kube; pnpm, uv, composer, nuget already existed | js-build-caches and python-tool-caches (per project on Windows), mise (cache and installs share one folder), asdf (no Windows) |
| 64-ai-tools | all 12 rules | none |
| 66-dev-app-caches | Postman, Insomnia, MongoDB Compass, GitHub Desktop | TablePlus, DBeaver, Charles (no cache-only folder), Proxyman (Mac only) |
| Android | idle emulators, SDK cache | none |
| Logs | Claude, JetBrains, Android Studio | CoreSimulator (no iOS Simulator); old crash reports already covered by crash dumps and error reports |
| Projects | `.build`, CACHEDIR.TAG build output | none |
| Engine | open-files snapshot, pre-remove size check, git-tracked build folders, excluded folders, protected folders, tool folders for commands | none |

## Differences from the plan

- `85-logs` doesn't list JetBrains' `java_error_in_*.log` / `jbr_err_pid*.log`: they sit directly in the profile,
  where the safety policy refuses any item (too shallow).
- `.m2\repository`, `pipx` and `%APPDATA%\terraform.d` aren't protected as a whole: `maven-repository` offers
  `.m2\repository` itself, and the other two hold only what their rules offer or nothing DevSweep touches.
- The excluded list lives in `Core/Safety`, not `Core/Settings`.

## Tests

- Unit (`Core.Tests/Packs/MoreCachesTests.cs`): version names, emulator name/API/"ago", size classes, excluded
  folders (contains, touches, normalise, file round trip), conda/env/default locations, git-tracked refusals, full
  program paths, CACHEDIR.TAG signature; rule-id list (P14 ids in separate commented blocks); detector kinds.
- Accuracy (real NTFS): 13 new rows in `PackPathRuleTests`; 4 dev app caches in `EditorCacheRuleTests` (installed and
  gone); `Rules/MoreCachesRuleTests.cs`: agent builds (hard link, copy plus running build, launcher, can't tell /
  missing command), emulators (old with ini, recent, locked), logs and Codex staging by age, build folders (git-tracked
  never listed with real git, CACHEDIR.TAG, Swift, untagged left alone), excluded folders in rules and idle projects,
  a file held open by another process leaves its path out; `CleanerTests`: grown, git-tracked and excluded items refused.
- App: excluded folders add/remove/rescan event; Settings sections and search counts.

## Not done / not verified

- On CI's standard-user pass, Restart Manager answers "access denied" (`RmGetList` error 5, as the existing cleaner
  test already shows), so the scan-time open-files check can't name holders there: nothing is left out and the
  cleaner's own check before removal (which falls back to opening each file) still stops the removal. The test
  accepts that case; the "left out, named" path is verified on the administrator pass.
- A symbolic-link command for `agentVersions` is handled (the link target picks the build) but not tested on CI,
  where creating symlinks needs Developer Mode or an administrator; hard link, copy and launcher are tested.
