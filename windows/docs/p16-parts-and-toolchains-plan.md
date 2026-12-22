# P16 plan: parts everywhere, Gradle daemons, Kotlin/Native

Source: `full-parity-plan.md` (branch `windows-parity-plan`), milestone P16. Branch `windows-p16-parts-and-toolchains`
off `main` (P14, P15, P17 and P18 merged). Only `windows/` changes.

## What the Mac does (origin/main)

- `gradle-daemons` (`10-package-caches.yml`): the whole `~/.gradle/daemon` folder, `paths` detector, `delete`, blocker
  `GradleDaemon`, "Run gradle --stop first". It does **not** keep any version. Windows already ports it as
  `gradle-daemon-logs` (same path, same texts, no blocker: Windows blockers are process names and the daemon is `java.exe`).
- `kotlin-native-old` (`50-toolchains.yml`): `versionedSiblings` over `~/.konan`,
  `^kotlin-native-prebuilt-macos-aarch64-(?<version>…)$`, keep 1, trash then delete. Windows has nothing for `.konan`.
- `browserProfileCaches` (`Detectors+Phase3.swift`): **one** finding per browser, title "<Browser> cache", subtitle
  "N profiles · choose which in Review", one part per profile named from `Local State` `profile.info_cache[*].name`
  (Guest / System for those folders), every part ticked; part subtitle: the folder when two profiles share a name, the
  account, "the profile <Browser> opens with" or "used <ago>". Explain uses `{{count}}`.
- CLI: `scan` prints findings without parts; `scan --json` encodes `Finding` (parts included). There is no `clean` verb:
  `apply-plan --confirm` reads the app's plan with `excludedParts` per item. So no Mac flag names to copy.

## Windows work

1. **Gradle daemons.** Rename `gradle-daemon-logs` to the Mac id `gradle-daemons` and make it Windows-careful:
   `versionedSiblings` over `{gradleHome}\daemon` (version folders such as `8.5`, `8.10.2`, `8.11-rc-1`), keep the
   newest one. That's the version the newest Gradle on the PC runs its daemon from, and a running daemon of that version
   holds files open, which Windows can't remove. Older version folders go, and so do their logs and registries. `delete`
   and the Mac's texts. An older daemon that is still running is caught by the open-files check and Review's lock check,
   as with any cache. Ignoring the old id still hides nothing new; the release notes give the rename.
2. **Kotlin/Native.** `kotlin-native-old` in `50-toolchains.yml`: `{Profile}\.konan`,
   `^kotlin-native-prebuilt-windows-x86_64-(?<version>[0-9][0-9.]*)$`, keep 1, trash then delete, the Mac's texts.
3. **Browser caches with profile parts.** `browserCaches` returns one candidate per browser `User Data` folder (key
   `profiles`). Each profile with any cache folder is one part. Its main path is the first cache folder, and `Also` holds
   the profile's other cache folders (Cache, Code Cache, GPUCache, DawnGraphiteCache, DawnWebGPUCache), so no path the old
   per-profile items covered is lost. Names come from `Local State`, as on the Mac. Every part is ticked. The running
   browser blocks the whole finding, as today. Chrome, Edge and Brave (the browsers Windows covers) get the Mac's
   `{{count}}` texts.
4. **CLI parts.**
   - `devsweep scan` prints each finding's id, plus its parts under it (`[x]`/`[ ]`, name, size, subtitle).
     `scan --json` already has `parts` (it serializes `Finding`); a test pins the shape.
   - New `devsweep clean <finding-id or rule-id>... [--part <name or path>]... [--all-parts] [--action delete|trash|command] [--json] [--confirm]`.
     It scans (exact sizes), picks the findings, and chooses parts:
     - default: the parts ticked by default;
     - `--part`: only those, matched by name or path, across the chosen findings;
     - `--all-parts`: every part.
     Without `--confirm` it prints what would happen (Review's planner: outcome, commands, blockers) and changes
     nothing, like the Mac's `apply-plan`. With `--confirm` the real `Cleaner` removes only the chosen parts, and History
     records it as in the app.
   - The choosing logic (`PartSelection`) and the part lines are in Core, so Core tests cover them.
5. **Chocolatey password.** The P17 install line put `$env:PGPASSWORD` into `--params`, so spaces and `"` broke it.
   Chocolatey now gets a random letters-and-digits password. The next line sets the real password with
   `ALTER ROLE CURRENT_USER PASSWORD '…'`. psql reads that statement from standard input (UTF-8, `'` doubled), so the
   password is never on a command line. Test.
6. **Sample fix.** "Old Claude Code versions" gets its three version folders as paths, so the inspector says
   "3 locations".
7. **Sample/tour.** Chrome cache becomes one item with three profiles. A new Edge cache item has two profiles (Edge isn't
   running). New shots `inspector-browser-profiles` and `review-browser-profiles` (light, dark, hc). The tour unticks one
   Edge profile and checks that the plan holds the other profile's cache folders only.
8. Docs: `p16-parts-and-toolchains.md`, `release-notes/NEXT.md`, `parity-checklist.md`.

## Tests

- Core: `PartSelection` (defaults, names, paths, ambiguous, unknown, all-parts, finding without parts, rule-id lookup), part
  text lines, JSON shape of parts, the rules load (ids), the Chocolatey lines.
- Accuracy (real NTFS): browser caches → one finding with named profile parts and exact sizes, and cleaning one part
  removes only that profile's cache folders. Gradle daemons keep the newest version. Kotlin/Native keeps the newest
  and ignores other targets.
- App: Chrome sample picker label and plan, Claude versions inspector location count.
