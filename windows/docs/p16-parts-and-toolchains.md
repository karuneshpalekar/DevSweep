# P16: browser profiles as parts, parts in the CLI, Gradle daemons, Kotlin/Native (done)

Plan: [p16-parts-and-toolchains-plan.md](p16-parts-and-toolchains-plan.md). Mac source (origin/main):
- `Rules/20-browsers-and-ai.yml` and `Detectors+Phase3.swift` (`browserProfileCaches`);
- `Rules/10-package-caches.yml` (`gradle-daemons`) and `Rules/50-toolchains.yml` (`kotlin-native-old`);
- `Sources/devsweep/main.swift`.

Branch `windows-p16-parts-and-toolchains` (not merged into `main`).

## What changed

**Browser caches, one part per profile** (`Packs/Detectors/BrowserDetectors.cs`).
- `browserCaches` now returns one candidate per browser `User Data` folder (key `profiles`, so the id is
  `chrome-cache:profiles`), titled "Chrome cache", with the subtitle "N profiles · choose which in Review".
- Each profile with at least one cache folder is one part (kind `profiles`), ticked by default as on the Mac.
  - The part's main path is its first cache folder. The profile's other cache folders (`Code Cache`, `GPUCache`,
    `Dawn*Cache`) are its `Also` paths, so every path the old per-profile items covered is still covered.
  - Names come from `Local State` `profile.info_cache[*].name`; Guest and System for those folders.
  - Subtitle (`PartSubtitle`, the Mac's rule): the folder when two profiles share a name, the account, then "the
    profile Chrome opens with" or "used <ago>".
- The rule's blocker (`chrome`, `msedge`, `brave`) still blocks the whole item while the browser runs. The open-files
  check drops a part whose main folder is in use.
- Chrome, Edge and Brave texts follow the Mac: `{{profiles}}` ("3 profiles") and `{{profileNames}}`. These are all the
  Chromium browsers Windows covers.

**Parts in the command line.**
- `devsweep scan` prints each finding's id, and under it every part: `[x]`/`[ ]`, name, size, subtitle.
  `scan --json` already carried `parts` (it serializes `Finding`); a test pins the shape (`title`, `size`, `kind`,
  `selectedByDefault`, `also`; no `allPaths`).
- New `devsweep clean <id>... [--part <name or path>]... [--all-parts] [--action delete|trash|command] [--json] [--confirm]`.
  The Mac has no clean verb (cleaning goes through `apply-plan --confirm` with `excludedParts` from the app), so the
  flags follow the brief.
  - It scans with exact sizes. Each id is a finding id or a rule id (all its findings).
  - Parts: the defaults (Review's starting ticks); `--part` (name ignoring case, or a path, across all chosen findings);
    or `--all-parts`. An unknown name, a name two parts share, or `--part` with `--all-parts` stops everything with a
    message.
  - Without `--confirm` it prints Review's plan (outcome, the chosen parts as `[x]`/`[ ]`, commands, blockers) and
    changes nothing. With `--confirm` the real `Cleaner` runs `ReviewPlan.Runnable`: the user's History, quarantine and
    Recycle Bin, the folders DevSweep never scans, and the same safety guard as `scan`.
  - Exit code: 0 done; 1 something blocked or failed; 2 bad input.
- The logic is in Core (`Cleaning/PartSelection.cs`: `PartSelection.Choose/Defaults/Matching/Lines/Summary`,
  `FindingLookup.Find`), so it is unit-tested; the CLI only wires it.

**Rules.**
- `gradle-daemons` replaces `gradle-daemon-logs` (the Mac's id).
  - It uses `versionedSiblings` over `{gradleHome}\daemon` (`8.5`, `8.10.2`, `8.11-rc-1`...), keeps the newest
    version, and deletes the rest.
  - The Mac takes the whole folder and blocks on a `GradleDaemon` process. Windows blockers are process names, and the
    daemon is `java.exe`. Keeping the newest version leaves the folder a running daemon most likely writes to. An older
    daemon still running is caught by the open-files check.
- `kotlin-native-old`: `versionedSiblings` over `{Profile}\.konan`,
  `^kotlin-native-prebuilt-windows-x86_64-(?<version>…)$`, keeps 1. It only moves to the Recycle Bin: Windows allows
  `delete` only for `rebuilds`, and the Mac's `oldVersion` risk is kept.

**Chocolatey PostgreSQL password (P17 fix).**
- The install line no longer has `$env:PGPASSWORD` in `--params`. Chocolatey gets `$TempPassword` (24 random letters and
  digits).
- The next line sets the real password with `ALTER ROLE CURRENT_USER PASSWORD '…'`. psql reads the statement on
  standard input (`$OutputEncoding` UTF-8, `PGCLIENTENCODING=UTF8`, every `'` doubled), logged in with the temporary
  password. Then `$env:PGPASSWORD` is restored.
- The password never appears on a command line, and any character works.

**Sample fix (P14).** "Old Claude Code versions" now has its three version folders as paths, so the inspector says "3
locations".

**Sample data and tour.**
- Chrome cache is one item with 3 profiles: Alex (opens with), Work, Old test. Chrome is running, so the item is
  blocked.
- New Edge cache item with 2 profiles (Personal, Contoso).
- New shots `inspector-browser-profiles` and `review-browser-profiles` in light, dark and high contrast. The tour checks:
  - the inspector heading;
  - both picker labels ("All 3 profiles selected", "1 of 2 profiles selected");
  - the clean plan holds only Edge's Personal profile with both its folders;
  - Chrome has its Quit data.
- Review's part picker now names its header toggle for screen readers. The `review` shot's tab-order check found it
  unnamed once Chrome had a picker.

## Tests
- **Core** (`Cleaning/PartSelectionTests.cs`): defaults, `--all-parts`, names ignoring case, paths with a trailing
  slash, the finding's order, unknown, ambiguous and whole-item names, one name across two findings, lookup by id or
  rule id, the `scan` part lines and the summary, the JSON shape, and the browser part subtitle.
  `RulePackParserTests` (ids, `gradle-daemons`, `kotlin-native-old`).
  `PostgresUpgradeTests.The_chocolatey_install_never_puts_the_password_on_a_command_line`.
- **Accuracy** (real NTFS):
  - `PackDetectorTests.Browser_caches_per_profile_and_unused_profiles`: one Chrome item with "Work" and "Old", `Also`,
    exact sizes, the explanation, Edge blocked, Brave.
  - `PartsAndToolchainsRuleTests`:
    - `--part work` chosen through `PartSelection` and cleaned with the real `Cleaner` removes the profile's three
      cache folders, and nothing of the other profiles, its History or Local State. Two profiles named the same are
      refused by name and accepted by path.
    - Gradle keeps `8.12` and offers `8.5`, `8.10.2`, `8.11-rc-1`.
    - Kotlin/Native keeps 2.1.0 and ignores other targets and `dependencies`.
    - Windows PowerShell evaluates the real `ALTER ROLE` expression from `ChocolateySetPassword` for passwords with
      spaces, `"`, `'`, `\`, `$`, `` ` ``, `;` and `|`, and the statement keeps each one intact.
- **App** (`PartsViewModelTests`): the browser item's heading, note, parts and sizes; the Review labels and the plan
  after unticking one Edge profile; the Claude versions item's 3 locations.

## Screenshots (looked at)
Branch `windows-screenshots`, folder `windows-p16-parts-and-toolchains/{light,dark,hc}`.
- `inspector-browser-profiles`: "Microsoft Edge cache", 530 MB, "Rebuilds itself", "2 profiles · choose which in
  Review".
  - Why: "530 MB across 2 profiles (Personal and Contoso)".
  - Checks: only cache folders; each profile can be left out.
  - "2 profiles": Personal ("the profile Microsoft Edge opens with", 340 MB) and Contoso
    ("alex@contoso.example · used yesterday", 190 MB), then "All are selected. Untick any you want to keep in Review."
- `review-browser-profiles`: "Review 2 items", "340 MB is freed right away".
  - "Can't be cleaned right now": Chrome cache, "Close chrome first.", its picker collapsed ("All 3 profiles selected"),
    Quit Chrome, 870 MB.
  - "Deleted right away": Microsoft Edge cache, picker "1 of 2 profiles selected" with Personal ticked and Contoso
    unticked, 340 MB.
  - Button "Clean 1 item".
  - An earlier run, before Chrome's picker was collapsed for the shot, showed Chrome's three ticked profiles (Alex
    512 MB, Work 286 MB, Old test 72 MB) next to Quit Chrome.
- `inspector-agent-versions` (light): "Old Claude Code versions" now ends with "3 locations" (was "1 location").
- Light, dark and high contrast are all readable. In high contrast the checkboxes, links and the focus rectangle are
  visible. The tab-order and contrast checks report 0 offenders and 0 unnamed controls.

## Not verified
- `devsweep clean` itself is not run in CI (the workflow is outside `windows/` and runs only `scan`). Its parts are
  covered: the choice and text in Core tests, and the choice plus the real cleaner on NTFS.
- No real Chrome, Edge or Brave profile on a PC. The layout and `Local State` follow the existing P3 detector and the
  Mac.
- The Chocolatey `postgresql` package and a real `ALTER ROLE` were not run. The test covers only PowerShell's side of
  building the statement.
- Gradle's daemon folder names on Windows are assumed to match the Mac's (`<version>`), as Gradle documents.
