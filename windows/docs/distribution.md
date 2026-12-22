# Distribution: winget and Scoop

DevSweep for Windows is published as a GitHub release `windows-v<version>` (setup, portable zip, CLI
zip, `SHA256SUMS.txt`). Since 0.3.0 (P18) the release workflow also writes a **winget** manifest set and a
**Scoop** manifest from those files. Nothing is sent anywhere automatically: you submit to winget and
update the Scoop file yourself, with the steps below.

| | |
|---|---|
| winget package | `KaruneshPalekar.DevSweep` (moniker `devsweep`), Inno Setup installer, per user, schema 1.9.0 |
| Scoop manifest | `windows/scoop/devsweep.json` on `main`, installed by URL; portable zip, `devsweep` shim, Start Menu shortcut |
| Templates | `windows/distribution/templates/` |
| Generator | `windows/distribution/New-DistributionManifests.ps1` (PowerShell 7) |
| Validator | `windows/distribution/validate-manifests.py` (official schemas, vendored in `windows/distribution/schemas/`) |

## What the release workflow does

`windows-release.yml` (manual) after packaging:

1. runs the generator with the build's `SHA256SUMS.txt`, writing
   `artifacts/distribution/<v>/winget/manifests/k/KaruneshPalekar/DevSweep/<v>/*.yaml` and
   `artifacts/distribution/<v>/scoop/devsweep.json`;
2. validates them against the winget 1.9.0 and Scoop JSON schemas plus DevSweep's own checks (URLs,
   hashes equal `SHA256SUMS.txt`, product code, `checkver` regex), and runs `winget validate` if winget is
   on the runner;
3. uploads them as the artifact `devsweep-windows-<v>-manifests`;
4. with **publish** ticked, also attaches `devsweep.json` and `winget-manifests-<v>.zip` to the (draft)
   release.

`windows.yml` does a dry run on every push (placeholder hashes) so a broken template fails early.

## After a release is published

The manifests point at `https://github.com/karuneshpalekar/DevSweep/releases/download/windows-v<v>/...`,
so these steps only work once the release is **published** (not a draft): winget's and Scoop's
downloads must succeed.

### 1. Submit to winget (once per release)

**Option A: wingetcreate (simplest).** On a Windows PC:

```powershell
winget install Microsoft.WingetCreate
# First release (0.3.0): submit the manifests the workflow generated.
Expand-Archive winget-manifests-0.3.0.zip -DestinationPath wm      # from the release assets
winget validate --manifest wm\manifests\k\KaruneshPalekar\DevSweep\0.3.0
wingetcreate submit --token <a GitHub token with public_repo> wm\manifests\k\KaruneshPalekar\DevSweep\0.3.0
# Later releases, once KaruneshPalekar.DevSweep is in winget-pkgs, either submit the generated folder the
# same way, or let wingetcreate update the previous manifest:
wingetcreate update KaruneshPalekar.DevSweep --version 0.3.1 `
  --urls https://github.com/karuneshpalekar/DevSweep/releases/download/windows-v0.3.1/DevSweep-0.3.1-win-x64-setup.exe `
  --submit --token <token>
```

`wingetcreate submit` forks `microsoft/winget-pkgs` under your account and opens the pull request.

**Option B: a pull request by hand.**

1. Fork https://github.com/microsoft/winget-pkgs and clone your fork.
2. Copy the folder `manifests/k/KaruneshPalekar/DevSweep/<v>/` from `winget-manifests-<v>.zip` into
   the same path in the fork.
3. Optional local check: `winget settings --enable LocalManifestFiles` (as administrator), then
   `winget validate --manifest manifests\k\KaruneshPalekar\DevSweep\<v>` and
   `winget install --manifest manifests\k\KaruneshPalekar\DevSweep\<v>`.
4. Commit (`New version: KaruneshPalekar.DevSweep version <v>`, or `New package: ...` the first time),
   push, and open a pull request against `microsoft/winget-pkgs` `master`. Fill in the checklist.

The winget-pkgs bots then validate, download the installer, scan it and install it in a sandbox. DevSweep
is not code-signed, which is allowed; if the scan flags it, a moderator reviews it. A first package
usually takes a few days. The pull request needs your answers to any moderator comments.

Once merged: `winget install KaruneshPalekar.DevSweep` (or `winget install devsweep`), `winget upgrade`,
`winget uninstall`. winget matches the installed app through the product code
`{3F6C7A52-8B1E-4D5A-9C3E-6D1F0A7B2E94}_is1` (the installer's AppId, which must never change).

### 2. Update the Scoop manifest (once per release)

From a checkout of `main`, on any OS with PowerShell 7:

```powershell
./windows/distribution/New-DistributionManifests.ps1 -Version 0.3.0 -FromRelease -UpdateScoopBucket
git diff windows/scoop/devsweep.json          # version, url, hash, extract_dir
git add windows/scoop/devsweep.json
git commit -m "windows: Scoop manifest for 0.3.0"
git push                                       # or open a pull request
```

`-FromRelease` downloads the published `SHA256SUMS.txt`; the file is identical to the `devsweep.json`
release asset, so copying that asset to `windows/scoop/devsweep.json` works too. Then:

```powershell
scoop install https://raw.githubusercontent.com/karuneshpalekar/DevSweep/main/windows/scoop/devsweep.json
devsweep rules validate     # the command line works
scoop update devsweep        # picks up the newer manifest from the same URL
scoop uninstall devsweep     # %LOCALAPPDATA%\DevSweep (settings, History, quarantine) is kept
```

The manifest has `checkver`/`autoupdate`, so Scoop's own tooling (`checkver.ps1 devsweep -u` in a bucket)
can also update it from the newest `windows-v<x.y.z>` release.

**Why not `scoop bucket add`?** A Scoop bucket is a repository with manifests at its root or in
`bucket/`. This repository keeps Windows files under `windows/`, so the manifest is installed by URL.
If you want `scoop bucket add devsweep <url>` later, create a small `scoop-devsweep` repository with
`bucket/devsweep.json` (the same file), or submit the manifest to ScoopInstaller/Extras.

## Checking the templates locally

```powershell
./windows/distribution/New-DistributionManifests.ps1 -Version 0.3.0 -Placeholder -OutputDir out
python -m pip install pyyaml jsonschema
python -I windows/distribution/validate-manifests.py --manifests out --version 0.3.0
```

The vendored schemas come from `microsoft/winget-cli` (`schemas/JSON/manifests/v1.9.0/`) and
`ScoopInstaller/Scoop` (`schema.json`); refresh them from there when moving to a newer manifest version.
