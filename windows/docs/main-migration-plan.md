# Plan: bringing the C# Windows app into main (migration)

Status: **approved 2026-12-10: D1 (a) retire `Windows/`, D2 Mac-only release.yml, D3 now (recommended)**. Nothing has been merged into `main` and our Windows flow is
unchanged: branch `windows`, folder `windows/`, workflow `.github/workflows/windows.yml` (4 jobs) and the release
candidate built on every push (artifact "release candidate files").

## 1. Where things stand

| Branch | What it is | vs main |
|---|---|---|
| `main` | Mac app 0.9.9 + Mac features up to `56c0bae` (more caches), **plus another session's Windows port** merged as PR #2: folder `Windows/` (WinUI app over the Mac's Swift `devsweep.exe`), Swift core built on Windows, `scripts/package-windows*.ps1`, `docs/windows/`, Windows jobs in `ci.yml`, `v*-windows-preview*` tags | – |
| `feat/windows`, `feat/more-caches` | the other session's branches | already in main |
| `claude/beautiful-heisenberg-iuohgd` | other session: `release.yml` (manual, version input) publishing the **Mac app and the `Windows/` build** together, bump to **0.10.0**, `docs/release-notes/0.10.0.md` | 2 ahead of main |
| `windows` (ours) | the native C# app in `windows/` (M0–M7, P0–P13), CI `windows.yml`, `windows-release.yml`, version 0.2.0 | 199 ahead, 22 behind main |

**Conflicts if merged as is**
- Two Windows apps in one repository.
- Case collisions on Windows checkouts (`Windows/` and `windows/` are one folder there): `windows/.gitignore` vs
  `Windows/.gitignore`, `windows/global.json` vs `Windows/global.json`; both apps' files would land in one folder.
- `README.md` (both edited), `.gitignore` (both edited).
- `release.yml` builds the `Windows/` port for 0.10.0; `ci.yml` builds and tests `Windows/`.

## 2. Principles (from the user)
- Keep the C# app's flow as it is: its folder, its workflow, its release-candidate download, its version line (0.2.x).
- Mac and Windows release separately; nothing in our flow changes until this plan is approved.

## 3. Steps
1. **Decide the fate of `Windows/`** (D1) on a migration branch `windows-into-main` cut from `main`.
2. **Merge `windows` into that branch** (no history rewrite): resolve `README.md` (one "On Windows 11?" section
   pointing at our app), `.gitignore` (union).
3. **CI**: keep `windows.yml` unchanged except adding `main` to its push branches, so main builds the release
   candidate too; in `ci.yml` remove the jobs that build `Windows/` (if D1 retires it); keep the Mac and Linux jobs.
   Add a small CI check that fails if two paths differ only by case.
4. **Release flows** (D2): Mac uses `release.yml` (from the other branch) for 0.10.0, Mac only; Windows keeps
   `windows-release.yml` (tag `windows-v0.2.0`, draft first), run only when the user says so after the walk-through.
5. **Docs**: one Windows section in the root README; `docs/windows/` from the other port retired or moved with it.
6. **Verify on the branch**: both workflows green; a Windows checkout of the branch has no case collisions
   (CI check); the release candidate builds from `main`'s commit.
7. **Pull request** `windows-into-main` → `main`, user reviews, merges. From then on `windows/` work happens on
   branches off `main` with the same CI; the `windows` branch is kept for history.

## 4. Decisions
- **D1. The other port `Windows/`:** (a) retire it from `main` (recommended: ours supersedes it; its history stays
  in git and its tags stay), (b) move it to `windows-swift-preview/` and keep building it, (c) keep it as the shipped
  Windows app and leave ours on its branch.
- **D2. Releases:** Mac 0.10.0 via `release.yml` with its Windows half removed (recommended, separate flows), or
  merge `release.yml` unchanged later.
- **D3. Timing:** do the migration now as a sub-chat (recommended), or after the 0.2.0 walk-through.
