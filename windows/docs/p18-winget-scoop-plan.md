# P18 plan: winget and Scoop

Status: plan (2026-12-22). Decision D2 of the [full parity plan](https://github.com/karuneshpalekar/DevSweep/blob/windows-parity-plan/windows/docs/full-parity-plan.md):
winget and Scoop are in Windows 0.3.0, and the person submits the winget pull request themselves.
Nothing in this milestone pushes to microsoft/winget-pkgs, to a Scoop bucket elsewhere, or to any other
repository, and nothing creates a tag or a release.

## What we ship today (unchanged)

`scripts/release.ps1` (run by `windows-release.yml`) builds three files and `SHA256SUMS.txt`:

| File | What | Notes for packaging |
|---|---|---|
| `DevSweep-<v>-win-x64-setup.exe` | Inno Setup 6, **per user** (`PrivilegesRequired=lowest`), `%LOCALAPPDATA%\Programs\DevSweep` | AppId `{3F6C7A52-8B1E-4D5A-9C3E-6D1F0A7B2E94}`, so the Apps & features key is `{3F6C7A52-8B1E-4D5A-9C3E-6D1F0A7B2E94}_is1`; DisplayName `DevSweep for Windows`, publisher `DevSweep`; silent `/VERYSILENT /SUPPRESSMSGBOXES /NORESTART`; MinVersion 10.0.22621 |
| `DevSweep-<v>-win-x64-portable.zip` | the published app folder in a top folder `DevSweep-<v>-portable\` | already contains the CLI as `scripts\devsweep.exe` (the M7 accuracy kit) |
| `devsweep-cli-<v>-win-x64.zip` | `devsweep.exe` in `devsweep-cli-<v>-win-x64\` | |

Settings, History and the quarantine live in `%LOCALAPPDATA%\DevSweep`, never next to the exe.

## winget

- **PackageIdentifier `KaruneshPalekar.DevSweep`** (Publisher.Package, as winget-pkgs expects; the
  publisher segment is the GitHub owner). Moniker `devsweep`.
- Multi-file manifest set, schema **1.9.0** (what winget-pkgs requires: version, installer and
  defaultLocale `en-US` files), under `manifests/k/KaruneshPalekar/DevSweep/<v>/`.
- One installer: `InstallerType: inno`, `Scope: user`, `Architecture: x64`, `InstallerUrl`
  `https://github.com/karuneshpalekar/DevSweep/releases/download/windows-v<v>/DevSweep-<v>-win-x64-setup.exe`,
  the SHA-256 from `SHA256SUMS.txt`, `ProductCode` and `AppsAndFeaturesEntries` (the `_is1` key, the
  display name and publisher above) so `winget upgrade` and `winget uninstall` match the installed app,
  `UpgradeBehavior: install` (the setup upgrades in place), `MinimumOSVersion: 10.0.22621.0`. Silent
  switches: winget's defaults for `inno` are ours; they are written out anyway (`Silent`,
  `SilentWithProgress`) so the manifest says exactly what runs. No dependencies (self-contained, Native AOT).
- The CLI is not part of the winget package (the installer does not put it on PATH); Scoop and the CLI
  zip cover it.

## Scoop

- One manifest, `devsweep.json`, from the **portable zip** (`extract_dir` `DevSweep-<v>-portable`):
  `bin` `scripts\devsweep.exe` (the shim is `devsweep`), `shortcuts` `DevSweep.exe` as "DevSweep",
  no `persist` (nothing is stored beside the exe).
- `checkver` reads the GitHub releases API and takes the newest `windows-v<x.y.z>` tag (Mac `v*` tags and
  pre-releases do not match); `autoupdate` points at the same file names and reads the hash from the
  release's `SHA256SUMS.txt`.
- **Hosting (cleanest option that needs nothing outside this repo):** the manifest is committed at
  `windows/scoop/devsweep.json` on `main`, and people install it by URL:
  `scoop install https://raw.githubusercontent.com/karuneshpalekar/DevSweep/main/windows/scoop/devsweep.json`.
  `scoop bucket add` needs a `bucket/` folder at a repository's root (or a separate repository), which
  would touch files outside `windows/`; that is left as a later option (a `scoop-devsweep` repository, or
  a submission to ScoopInstaller/Extras) for the person to decide.
- The file appears on `main` only after 0.3.0 is published: the person runs
  `windows/distribution/New-DistributionManifests.ps1 -Version 0.3.0 -FromRelease -UpdateScoopBucket`
  (downloads the published `SHA256SUMS.txt`, writes `windows/scoop/devsweep.json`) and commits it. No
  workflow pushes it.

## Generator, templates, validation

- `windows/distribution/templates/` holds the three winget YAML files and the Scoop JSON with
  `{VERSION}`, `{SETUP_SHA256}`, `{PORTABLE_SHA256}` placeholders.
- `windows/distribution/New-DistributionManifests.ps1 -Version <v> (-Sha256Sums <file> | -FromRelease | -Placeholder) -OutputDir <dir>`
  fills them in and writes `winget/manifests/k/KaruneshPalekar/DevSweep/<v>/*.yaml` and `scoop/devsweep.json`.
- `windows/distribution/validate-manifests.py` checks the output against the **official JSON schemas**
  (winget 1.9.0 and Scoop's `schema.json`, vendored in `windows/distribution/schemas/` so CI does not
  depend on a download) plus our own checks (identifier, version, URLs, hashes match the sums file,
  extract_dir, bin). `winget validate --manifest` also runs when winget exists on the runner; when it
  does not, the step says so and the schema check is the gate.
- `windows-release.yml`: after packaging, generate from the real `SHA256SUMS.txt`, validate, upload
  artifact `devsweep-windows-<v>-manifests`; with `publish` the release also gets
  `devsweep.json` and `winget-manifests-<v>.zip` as assets (still a draft by default).
- `windows.yml`: a cheap job on ubuntu (no build) that generates with placeholder hashes and validates,
  so every push checks the templates; plus `winget validate` on the windows job only if cheap (it is not:
  skipped there).

## Docs

- `windows/docs/distribution.md`: after a release, how to submit to winget-pkgs (wingetcreate, or a fork
  pull request with the generated files), how to update the Scoop manifest, and how to test both locally.
- `windows/README.md` install section: winget and Scoop commands, marked "after 0.3.0 is published".
- `windows/docs/p18-winget-scoop.md`: what was built and verified.

## Not in scope

Code signing, Chocolatey, a Microsoft Store listing, automatic winget-pkgs pull requests, a separate
bucket repository, changes to app code or the Mac release.
