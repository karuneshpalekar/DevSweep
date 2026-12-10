# Migration: the C# Windows app into main (done on `windows-into-main`)

Carries out [main-migration-plan.md](main-migration-plan.md) with the approved decisions:
D1 (a) retire the other port `Windows/` from `main`; D2 Mac 0.10.0 via `release.yml`, Mac only; D3 now.
Branch `windows-into-main`, cut from `main`, opened as a pull request to `main`. Nothing was merged into
`main` directly, nothing was tagged or released, no history was rewritten.

## What was merged

1. **`claude/beautiful-heisenberg-iuohgd`** (Mac 0.10.0): version bump in `project.yml` / `App/Info.plist`,
   `docs/release-notes/0.10.0.md` and `.github/workflows/release.yml`. Then, on top:
   - `release.yml` releases the **Mac app only**: the `windows` job is gone, `publish` needs only `mac` and
     uploads `*.dmg` and `*.sha256`.
   - `docs/release-notes/0.10.0.md` no longer promises a Windows build; it says DevSweep for Windows ships
     separately (starting with 0.2.0) and links `windows/README.md`.
2. **`windows`** (ours): the native C# app in `windows/`, `.github/workflows/windows.yml`,
   `.github/workflows/windows-release.yml`, version 0.2.0. History kept (merge commit, no rewrite).

## What was retired from main

The other session's port; its history and its tags stay in git.

- `Windows/` (the WinUI app over the Swift `devsweep.exe`, and its .NET tests)
- `scripts/package-windows.ps1`, `scripts/package-windows-app.ps1`
- `docs/windows/` (its README and PLAN)
- In `.github/workflows/ci.yml`: the jobs `windows-shared` (dotnet test `Windows/`), `windows-package`
  (packaged `Windows/`) and `windows-release` (attached it to releases), the `release: published` trigger
  and the `workflow_dispatch` "release" input that fed them. Without this, publishing the Mac 0.10.0
  release would have attached the retired port to it.

Kept in `ci.yml`: Core (Linux), Core and app (macOS), and **Core and CLI (Windows)**, which builds and tests
the Swift core (`Core/`) on a Windows runner. It does not use `Windows/`, so it stays; the Swift core and its
`win-*.yml` rules are untouched. Whether the Mac repo still wants the Swift core tested on Windows is for later.

## Conflicts

Only the two expected:

- `README.md`: one "On Windows 11?" line pointing at `windows/README.md` (the native app); the link to the
  retired `docs/windows/` guide and the `windows-x64-setup.exe` on the Mac release are gone.
- `.gitignore`: union (`/dist/` from main, `.claude/worktrees/` from `windows`).

## What did not change

- Our Windows flow: folder `windows/`, `windows-release.yml` untouched, `windows.yml` jobs untouched except:
  - `main` added to `on.push.branches` and `on.pull_request.branches`, so main builds the release candidate;
  - a first step in the first job that fails if two tracked paths are equal ignoring case
    (`git ls-files | sort -f | uniq -di` must be empty). `Windows/` and `windows/` would be one folder on a
    Windows or default macOS checkout; the check keeps that from coming back. It is empty on this branch.
- The Mac app (`App/`, `Core/`, `Config/`, `project.yml`, Mac scripts): as on main plus the 0.10.0 bump.

## Releasing afterwards

- **Mac 0.10.0:** Actions, Release, Run workflow, version `0.10.0` (tag `v0.10.0`, `.dmg` only). Then
  `scripts/update-tap.sh 0.10.0` on a Mac.
- **Windows 0.2.0:** Actions, windows-release, Run workflow (tag `windows-v0.2.0`, draft first), only when the
  user approves after the walk-through.

From now on `windows/` work happens on branches off `main` with the same CI; the `windows` branch is kept
for history.
