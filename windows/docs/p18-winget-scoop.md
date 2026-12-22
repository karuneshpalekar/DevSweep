# P18: winget and Scoop

Plan: [p18-winget-scoop-plan.md](p18-winget-scoop-plan.md). How to submit and update after a release:
[distribution.md](distribution.md). Decision D2: in Windows 0.3.0; the person submits the winget pull
request. Nothing in P18 pushes, tags, publishes or submits anything.

## Built

- **Templates** (`windows/distribution/templates/`): winget multi-file manifest set, schema 1.9.0, for
  `KaruneshPalekar.DevSweep` (version, installer, defaultLocale `en-US`) and the Scoop `devsweep.json`.
  - winget: `InstallerType: inno`, `Scope: user`, x64, silent switches written out, `UpgradeBehavior: install`,
    `ProductCode` and `AppsAndFeaturesEntries` = `{3F6C7A52-8B1E-4D5A-9C3E-6D1F0A7B2E94}_is1` (Inno AppId),
    `MinimumOSVersion: 10.0.22621.0`, moniker `devsweep`, MIT.
  - Scoop: the portable zip (`extract_dir` `DevSweep-<v>-portable`), `bin` `scripts\devsweep.exe`
    (the CLI already shipped inside the portable zip for the M7 kit), Start Menu shortcut, no `persist`,
    `checkver` on the releases API (newest `windows-v<x.y.z>`, skips Mac `v*` tags and pre-releases),
    `autoupdate` with the hash read from `SHA256SUMS.txt`.
- **Generator** `windows/distribution/New-DistributionManifests.ps1` (PowerShell 7): `-Sha256Sums`,
  `-FromRelease` (downloads the published sums) or `-Placeholder` (template check only);
  `-UpdateScoopBucket` writes `windows/scoop/devsweep.json` for the person to commit (refused with
  placeholder hashes).
- **Validator** `windows/distribution/validate-manifests.py`: official winget 1.9.0 and Scoop schemas
  (vendored in `windows/distribution/schemas/`), plus identifier/version in every file, release URLs,
  hashes equal `SHA256SUMS.txt`, product code, encoding, `checkver` and autoupdate hash regexes.
- **windows-release.yml**: after packaging, generate from the real sums, validate, `winget validate` when
  winget is on the runner, upload artifact `devsweep-windows-<v>-manifests`; with publish, the release
  also gets `devsweep.json` and `winget-manifests-<v>.zip`.
- **windows.yml**: job "winget and Scoop manifests (dry run, placeholder hashes)" on ubuntu, for the
  version.props version and a pre-release, and a check that placeholders never reach the bucket file.
- **Docs**: `distribution.md`; README install section has the winget and Scoop commands, marked
  "after 0.3.0 is published".
- Also: YamlDotNet 16.3.0 to 18.1.2 in `Directory.Packages.props` (the same line as P15): NuGet audit now
  flags 16.3.0 (GHSA-r5w3-c3gf-w53h) as an error, which broke every Windows build.

## Hosting Scoop

`windows/scoop/devsweep.json` on `main`, installed by URL
(`scoop install https://raw.githubusercontent.com/karuneshpalekar/DevSweep/main/windows/scoop/devsweep.json`).
The file does not exist until the person generates it after publishing 0.3.0 and commits it. A
`scoop bucket add` bucket needs its own repository (or a root `bucket/` folder), left for later.

## Verified

- `windows-release.yml` dispatch, version `0.3.0-rc.1`, publish off, at 81bd677:
  https://github.com/karuneshpalekar/DevSweep/actions/runs/51019779049 (green; release job skipped).
  The manifests were generated from the build's real `SHA256SUMS.txt`, passed the schema and DevSweep
  checks ("All manifest checks passed"), and **`winget validate` ran on the runner (winget v1.11.510):
  "Manifest validation succeeded."** Artifact `devsweep-windows-0.3.0-rc.1-manifests`.
- `windows.yml` on the branch, including the manifest dry run (see the P18 report for the final run).

## Not verified

- A real `winget install --manifest` and the winget-pkgs bots (need the published release URLs).
- `scoop install` from the manifest, `scoop update` of a URL-installed app, and that the login entry
  (Run key, from `Environment.ProcessPath`) keeps working across Scoop updates (Scoop starts the app
  through its `current` junction; the path should stay `...\apps\devsweep\current\DevSweep.exe`).
- `New-DistributionManifests.ps1 -FromRelease` (needs a published release).
