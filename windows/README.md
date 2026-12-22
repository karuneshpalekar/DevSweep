# DevSweep for Windows (beta)

> **Beta.** DevSweep for Windows is still in beta: it may have rough edges, so check what Review lists before you clean.
> Everything it removes goes to the Recycle Bin or its quarantine and can be restored from History.

The Windows port of DevSweep. See [PLAN.md](PLAN.md) for the goals, the
accuracy traps and the milestones. This folder holds milestones **M0** (the
solution skeleton, CI, and a spike proving the filesystem primitives every
size and every removal rests on) and **M1** (the filesystem layer and safety:
walker v2, the safety guard, quarantine, Restart Manager blockers, the cleaner
and History; see [M1](#m1-filesystem-layer-and-safety)) and **M2** (the rules
engine, named locations, the installed-apps inventory, the first detectors and
`devsweep scan`; see [M2](#m2-rules-engine-and-inventory)).

Windows 11 (22H2, build 22621) or later, x64.

## Install (Windows)

1. Download `DevSweep-<version>-win-x64-setup.exe` from the
   [Releases page](https://github.com/karuneshpalekar/DevSweep/releases) (releases tagged `windows-v<version>`).
2. Run it. It installs for you only (`%LOCALAPPDATA%\Programs\DevSweep`), with no administrator
   prompt, adds a Start Menu shortcut (and a desktop one if you tick it) and an entry in Settings, Apps.
3. **SmartScreen:** DevSweep is not code-signed yet, so Windows may show "Windows protected your PC".
   Click **More info**, then **Run anyway**. Check the download against `SHA256SUMS.txt` if you like
   (`Get-FileHash .\DevSweep-<version>-win-x64-setup.exe`).

The installer also puts the `devsweep` command on your PATH (for you only: it adds
`%LOCALAPPDATA%\Programs\DevSweep\scripts` to your user PATH, and uninstalling takes it off again). Open a new
terminal and try `devsweep scan`, `devsweep security` or `devsweep ports` (`--json` for each).

To upgrade, run a newer setup over the old one (it closes DevSweep and keeps your data). To uninstall,
use Settings, Apps; History, settings and the quarantine in `%LOCALAPPDATA%\DevSweep` are kept unless
you choose to delete them. Silent install/uninstall switches are in [M6](docs/m6-packaging.md).

**No installer:** `DevSweep-<version>-win-x64-portable.zip`. Right-click the zip, Properties, tick
**Unblock** (or `Unblock-File` in PowerShell), extract, run `DevSweep.exe`. The portable copy leaves your PATH
alone; the command is `scripts\devsweep.exe` inside it. The command line on its own is
`devsweep-cli-<version>-win-x64.zip`.

**Ask your coding agent:** in Settings, AI coding agents, add DevSweep's skill to Claude Code
(`%USERPROFILE%\.claude\skills\devsweep`) or Codex (`%USERPROFILE%\.agents\skills\devsweep`), or run
`devsweep skill install`. Then ask "what's filling up my disk?" or "is anything insecure on this PC?". The skill
covers DevSweep's read-only commands and tells the agent not to delete what they find: cleaning stays in the app,
where you review it. Remove takes away only the file DevSweep added.

**winget and Scoop (after 0.3.0 is published):**

```powershell
winget install KaruneshPalekar.DevSweep
scoop install https://raw.githubusercontent.com/karuneshpalekar/DevSweep/main/windows/scoop/devsweep.json
```

winget uses the installer above; Scoop uses the portable zip and adds the `devsweep` command and a Start
Menu shortcut. Until 0.3.0 is out and the winget pull request is merged, these commands do not work yet.
How the manifests are made and submitted: [distribution](docs/distribution.md).

### Build from source

.NET 10 SDK (see Build and test below). `./scripts/release.ps1` builds, packages and writes
`SHA256SUMS.txt` into `artifacts/release/<version>` and publishes nothing; the installer needs
[Inno Setup 6](https://jrsoftware.org/isdl.php) (`winget install JRSoftware.InnoSetup`). The version is
in `version.props`. Details: [M6](docs/m6-packaging.md).

## Build and test

You need the .NET 10 SDK (`global.json` pins 10.0.100 and rolls forward to
any newer 10.0 feature band).

```powershell
cd windows
dotnet build DevSweep.slnx -c Release
dotnet test tests/DevSweep.Core.Tests -c Release
dotnet test tests/DevSweep.Accuracy -c Release --logger "console;verbosity=detailed"
dotnet publish src/DevSweep.Cli -c Release -r win-x64 -o artifacts/cli   # Native AOT
artifacts\cli\devsweep.exe scan                                         # overview sizes; changes nothing
artifacts\cli\devsweep.exe scan --exact --explain --category packageCaches
artifacts\cli\devsweep.exe scan --json --project-root D:\src > scan.json
artifacts\cli\devsweep.exe rules validate                                # bundled + %LOCALAPPDATA%\DevSweep\Rules
artifacts\cli\devsweep.exe rules validate my-pack.yml
artifacts\cli\devsweep.exe inventory [--json]                            # installed apps, per source
artifacts\cli\devsweep.exe measure $env:USERPROFILE\.nuget\packages
artifacts\cli\devsweep.exe measure C:\some\folder --json --time-limit 30
artifacts\cli\devsweep.exe measure C:\some\folder --no-streams        # faster, no handle per file
artifacts\cli\devsweep.exe quarantine list                              # size and age of each item
artifacts\cli\devsweep.exe quarantine restore <id>
artifacts\cli\devsweep.exe quarantine empty --older-than 30 --yes
artifacts\cli\devsweep.exe history                                      # where every removed item went
artifacts\cli\devsweep.exe history restore <id>
```

The accuracy suite builds its fixtures (hard links, junctions, compressed and
sparse files, denied folders, paths over 260 characters) under
`%TEMP%\DevSweepFixtures` on a real NTFS volume and removes them afterwards.
It runs as a normal user. The two symbolic-link tests skip themselves when the
account may not create symlinks (no Developer Mode and no privilege); junctions
need no privilege.

CI (`.github/workflows/windows.yml`, `windows-latest`, x64) is the build and
test authority: restore, Release build with warnings as errors, both test
projects (TRX results uploaded as an artifact), the accuracy suite a second
time as a freshly created standard user (`eng/run-as-standard-user.ps1`), a
Native AOT publish of the CLI and a smoke run of `devsweep measure`,
`quarantine` and `history`, then `rules validate`, `inventory --json` and
`scan --json` as the administrator and again as the standard user. The scan and
inventory JSON of both runs are uploaded as the `golden-scan-windows-latest`
artifact (the first golden scan, PLAN 6).

## Layout

```
windows/
  DevSweep.slnx                 solution
  global.json                   .NET 10 SDK
  Directory.Build.props         shared settings: net10.0-windows10.0.22621.0, x64, nullable,
                                warnings as errors, recommended analyzers, code style in build
  Directory.Packages.props      central package versions
  .editorconfig
  src/
    DevSweep.Core/              engine, no UI
      NativeMethods.txt         Win32 APIs generated by CsWin32
      Platform/                 the filesystem layer (below)
        Recycling/              Recycle Bin checks, recycling, $I/$R index and restore
        Quarantine/             same-volume quarantine (move, list, restore, empty)
      Rules/                    rule model, YAML pack parser and schema checks, loader, templates
        Yaml/                   YAML to a node tree (YamlDotNet's parser only)
      Locations/                named roots: Known Folders, {Temp}, tool locations (Resolvers/)
      Inventory/                installed apps from every source (Collectors/), matching, .lnk reader
        Registry/               read-only registry abstraction, in-memory hives for tests
      Detectors/                one class per detector kind (Projects/: stale project artifacts)
      Scanning/                 Scanner, check runner, measuring, totals, ScanReport, re-measure
      Modules/                  modules, feature flags, EngineBuilder, DevSweepEngine
      Safety/                   SafetyGuard: path rules, protected folders, final-path check
      Cleaning/                 Cleaner, History store, command runner, the Finding/Action model
      Storage/                  atomic file writes, source-generated JSON
    DevSweep.Cli/               devsweep.exe (System.CommandLine, Native AOT, source-generated JSON)
    (DevSweep.App/)             WinUI 3 app: arrives in M4
  tests/
    DevSweep.Core.Tests/        unit tests of pure logic
    DevSweep.Accuracy/          fixture-based accuracy suite (PLAN section 6)
    DevSweep.Fixtures/          builds NTFS edge cases for the suite (also: a Cloud Files sync
                                provider, an exFAT virtual disk, a process holding a file open)
  rules/                        bundled Windows rule packs (YAML), embedded in DevSweep.Core
  eng/
    run-as-standard-user.ps1    runs the accuracy suite (and devsweep scan/inventory) as a new non-admin user (CI)
```

Engine conventions: small single-purpose types, Win32 only through CsWin32's
generated `PInvoke` (internal to each assembly), metadata-only file access, no
reflection-based serialisation (the Core project is built with
`IsAotCompatible`, so trim and AOT warnings fail the build).

## Accuracy primitives (the M0 spike)

All in `src/DevSweep.Core/Platform`. Each is proved by tests in
`tests/DevSweep.Accuracy` on the CI runner's NTFS volume.

| Primitive | How | Proved by |
|---|---|---|
| **On-disk size** (`FileInspector`) | `FILE_STANDARD_INFO.AllocationSize` from a handle opened with `FILE_READ_ATTRIBUTES` only; for compressed or sparse files `FILE_COMPRESSION_INFO.CompressedFileSize`; for WOF-compressed files (`compact /exe`, CompactOS) `GetCompressedFileSizeW` through the overlay filter | `AllocationSizeTests`: an ordinary file equals its length rounded up to clusters; an NTFS-compressed 4 MiB text file and a 16 MiB sparse file with a 12 MiB hole report less than their length and exactly what `GetCompressedFileSizeW` reports; a 1 TiB sparse file reports almost nothing; a WOF-compressed file reports its compressed size |
| **File identity and hard links** (`FileIdentity`, `HardLinkLedger`) | Volume serial + 128-bit file ID from `GetFileInformationByHandleEx(FileIdInfo)`, handle opened with `FILE_READ_ATTRIBUTES` and `FILE_FLAG_BACKUP_SEMANTICS \| FILE_FLAG_OPEN_REPARSE_POINT`; files with more than one link are counted once per walk; files whose links are not all inside the walk are reported as shared | `HardLinkTests`: all four names of a file share one identity; a folder holding a file and three hard links to it measures as one file; a link from outside makes the bytes "shared", so freeable = 0 |
| **Walker** (`DirectoryWalker`) | `FindFirstFileExW` (`FindExInfoBasic`, `FIND_FIRST_EX_LARGE_FETCH`) on `\\?\` paths, iterative (no recursion limit); every reparse point is recorded and never entered; size = allocation, deduped by file ID; time limit and cancellation return partial counts with `Complete = false` | `WalkerTests`: junctions (and symlinks where creatable) are listed, not followed, and their targets are not counted; a junction loop terminates; measuring a junction measures the link; a file 15 folders deep (path over 300 characters) is found; zero time limit and cancellation give `Partial`; a folder denied to Everyone counts as `AccessDenied` |
| **Cloud placeholders** (`CloudFiles`) | Classified from directory-entry attributes only: `RECALL_ON_DATA_ACCESS`, `RECALL_ON_OPEN` or `OFFLINE` mean "placeholder" (counted as 0 bytes, never opened); `PINNED`/`UNPINNED` or a cloud reparse tag without those bits mean "synced, local". All handles also use `FILE_FLAG_OPEN_NO_RECALL` | `CloudFilesTests` (unit). Real Cloud Filter fixtures are M1 |
| **Recycle Bin** (`Recycling/RecycleBin`) | Before recycling: no junction or link on the path (`ReparseGuard`), the drive is fixed, the bin is not turned off (policy `NoRecycleFiles`, BitBucket `NukeOnDelete`), the item (larger of logical and on-disk size) fits the limit (policy `RecycleBinSize` or BitBucket `MaxCapacity`). An unknown limit gives `Unknown`, never "can be restored". Recycles with `SHFileOperationW` (`FOF_ALLOWUNDO \| FOF_NO_UI \| FOF_NORECURSEREPARSE`) and checks the item is gone | `RecycleBinTests`: a small file leaves its folder and the bin's item count grows; an item over the limit is "would be permanent" and left alone; a 1 TiB sparse file is never called reversible; recycling a junction removes the link and keeps the target's files; an item reached through a junction is refused |

`WalkResult` carries `Bytes`, `LogicalBytes`, `Files`, `Complete`,
`ReparsePoints`, `SharedLinkBytes`, `CloudPlaceholderCount`, `AccessDenied`,
`Unreadable` and a `SizeConfidence` (`Exact`, `SharedLinks`,
`CloudPlaceholders`, `AccessDenied`, `Partial`; the most serious wins).
`devsweep measure <path> [--json]` prints all of it, laid out for comparison
with Explorer's "Size on disk", `fsutil` and `du -l`.

### Numbers from CI

From the first green run on `windows-latest` (Windows Server, NTFS, 4 KiB
clusters, run as the runner's admin account, no tests skipped):

| Fixture | Logical | DevSweep on-disk | Reference |
|---|---:|---:|---|
| Ordinary file | 100,000 | 102,400 | 25 clusters of 4,096 |
| NTFS-compressed text | 4,194,304 | 524,288 | `GetCompressedFileSizeW` 524,288 |
| Sparse, 12 MiB hole in 16 MiB | 16,777,216 | 4,194,304 | `GetCompressedFileSizeW` 4,194,304 |
| Sparse, 1 TiB, empty | 1,099,511,627,776 | 0 | |
| WOF (`compact /exe:xpress4k`) text | 4,194,304 | 311,296 | `GetCompressedFileSizeW` 311,296 |
| File + 3 hard links (1 MiB) | 4 names | 1,048,576, 1 file, 3 duplicates | `fsutil hardlink list` |
| 2,000 files, time limit 1/4 of a full walk | | 607 files, `Complete = false` | full walk 2,000 files in 46 ms |

Recycle Bin on the runner's C: drive: BitBucket `MaxCapacity` gave a limit
of 10,194,255,872 bytes; a 64 KiB file was recycled and the bin went from 0
to 1 item (`SHQueryRecycleBin`); the 1 TiB sparse file was judged "would be
permanent".

One finding: on Windows 11 / Server the WOF filter hides its reparse point
from `FindFirstFileExW` (the file shows as a plain `Archive` file, tag 0),
and `FILE_STANDARD_INFO.AllocationSize` already reports the compressed
allocation through the filter. The explicit WOF branch in `FileInspector`
stays for systems or modes where the tag is exposed.

### Gaps M0 left (all closed in M1)

- Alternate data streams were not counted: walker v2 counts them (`FileStreamInfo`).
- MFT-resident small files: decided and documented (below).
- Reparse-point folders were never entered: cloud-provider folders now are (attributes only); mount points are recorded, not blocked, never crossed.
- Paths of 260+ characters could not be recycled: they go to DevSweep's quarantine.
- One open per file for allocation and ID: listings now come from `FileIdExtdDirectoryInfo` (see the benchmark for what that does and does not buy).

## M1: filesystem layer and safety

Everything below is proved by the accuracy suite on the `windows-latest` runner
(Windows Server, NTFS, 4 KiB clusters), first as the runner's administrator and
then again as a freshly created standard user. Numbers are from CI run
[41805780286](https://github.com/karuneshpalekar/DevSweep/actions/runs/41805780286)
unless noted.

### Walker v2 (`DirectoryWalker`, `DirectoryLister`, `FileMeasurer`)

- Each folder is opened as itself (`FILE_LIST_DIRECTORY`, `FILE_FLAG_OPEN_REPARSE_POINT`,
  `FILE_FLAG_OPEN_NO_RECALL`) and listed with `GetFileInformationByHandleEx(FileIdExtdDirectoryRestartInfo /
  FileIdExtdDirectoryInfo)`: attributes, reparse tag, sizes and the 128-bit file ID for every entry,
  without opening the entries. The handle is checked to still be a folder (not a junction swapped in
  after its parent was listed) before it is listed.
- Where the class is unsupported (FAT, exFAT, some network file systems) the walk falls back to
  `FindFirstFileExW` for the rest of the walk; `WalkResult.Listing` says which was used.
- NTFS directory entries carry no link count, and their size copy is only updated under the name a
  file was written through, so every file still gets one metadata query and the fresh value is used:
  - default (alternate streams counted): one attribute-only handle per file, `FILE_STANDARD_INFO` +
    `FileStreamInfo` (+ `FILE_COMPRESSION_INFO` for compressed or sparse files);
  - `AlternateStreams = false` / `--no-streams`: `NtQueryInformationByName(FileStatInformation)`, no
    handle at all, link count and fresh sizes by name.
- Alternate data streams are added to `Bytes` and reported (`AlternateStreamCount`, `AlternateStreamBytes`).
  The WOF filter's `WofCompressedData` stream is excluded (it is the main stream's data).
- Small MFT-resident files: **decision: report what NTFS reports.** A 100-byte file reports 104 bytes of
  allocation (rounded to 8, held inside its 1 KiB MFT record, no clusters). Explorer's "Size on disk"
  shows 0. Either way it is under one cluster, and deleting it frees no clusters, which is inside the
  freed-space tolerance.
- Cloud-provider folders (cloud reparse tag, not a placeholder) are entered reading attributes only.
  A cloud folder that is itself still a placeholder (not populated) is counted as a placeholder and not
  listed, because listing it would ask the provider to fetch its contents. Every other reparse point
  (junction, symlink, volume mount point, WSL link, app alias, projected FS) is still a hard stop.
- All M0 guarantees hold (all M0 tests unchanged and passing): no reparse traversal, long paths,
  time limit and cancel with `Complete = false`, hard-link dedupe and "shared" detection, `SizeConfidence`.

| Proved by (`WalkerV2Tests`, `SecondVolumeTests`) | Result |
|---|---|
| Mixed tree (hard links inside and to outside, compressed, sparse, junction, ADS, 300+ char path): v2, v2 no-streams, forced fallback and the M0 walker | identical files (7), folders (15), duplicates (1), shared bytes (200,704), reparse points (1); bytes 1,900,560 with streams, 1,826,832 without; difference = the one 70,000-byte stream's 73,728 bytes |
| File with a 1 MiB stream and a 40-byte `Zone.Identifier` | main 4,096 + streams 1,048,616 = 1,052,712 on disk; 4,096 with `--no-streams` |
| 100-byte (MFT-resident) file | 104 bytes from the handle, from the listing walk and by name |
| Hard link written through its other name | walker reports the fresh 2,101,248 bytes (the stale-entry counter stayed 0 on this runner: NTFS had already updated the entry) |
| WOF (`compact /exe:xpress4k`) file | 311,296 bytes in every mode, no stream double count |
| exFAT volume (64 MB VHDX mounted in a folder) | `Listing = FindFirstFile`, 3 files, 114,688 bytes = sum of per-file allocation, `Exact` |

**Benchmark** (`WalkerBenchmarkTests`, 20,000 files in 401 folders, median of 5 walks after a warm-up,
run alone on the volume, administrator):

| Walker | Median | vs M0 |
|---|---:|---:|
| M0 (`FindFirstFileExW`, open every file) | 272.2 ms | 1.00x |
| v2 default (`FileIdExtd` listing + handle per file for streams) | 309.0 ms | 1.14x |
| v2 `--no-streams` (`FileIdExtd` listing + by-name query, no handle) | 116.4 ms | **0.43x** |
| v2 forced fallback (`FindFirstFileExW` + streams) | 307.9 ms | 1.13x |

All four give the same 20,000 files and 56,881,600 bytes. Counting alternate streams costs one extra
query per file, which is why the accurate default is a little slower than M0; without streams v2 is
2.3x faster than M0 (an earlier run: 494 / 625 / 193 / 631 ms, same ratios). The default stays
"streams on" for accuracy; `--no-streams` is there for whole-disk overviews.

### Cloud Filter placeholders (`CloudFilterTests`, `Fixtures/CloudSyncRoot`)

A real sync root is registered and connected (`CfRegisterSyncRoot`, `CfConnectSyncRoot`) by a test
provider whose callback table only counts requests, and dehydrated placeholders are created with
`CfCreatePlaceholders` (two files in the root, a populated cloud folder holding a third, plus an
ordinary file converted with `CfConvertToPlaceholder` whose data stays local). The filter was available
to both the administrator and the standard user; no skip.

| | Result |
|---|---|
| Placeholder attributes | `SparseFile, ReparsePoint, Offline, RecallOnDataAccess`, tag `0x9000401A` |
| Walk (v2, no-streams and fallback) | 3 placeholders (16 MiB in the cloud) counted as 0 bytes, `CloudPlaceholders` confidence, 2 cloud folders entered, the local cloud file counted (262,144 bytes), 0 reparse points |
| Never hydrated | after all three walks: `CfGetPlaceholderInfo` on-disk data = 0, attributes unchanged, provider got 0 FETCH_DATA and 0 FETCH_PLACEHOLDERS requests |
| Removal | the cleaner refuses a folder holding cloud-only files ("removing it would remove them from the cloud too"); nothing changed |

### Safety (`Safety/SafetyGuard`, PLAN 4.4)

- Protected: the profile and every Known Folder from `SHGetKnownFolderPath` wherever it is redirected
  (25 folders resolved on the runner, including Camera Roll, Screenshots, Start Menu, per-user
  Programs), `AppData` and its three roots, `%LOCALAPPDATA%\Microsoft`, `\Packages`, `\Temp`, `%TEMP%`,
  the tool dot-folders (`.ssh .gnupg .aws .kube .docker .gradle .android .nuget` and a few more), every
  OneDrive root (shell folder, `OneDrive*` variables, each account's `UserFolder`, `OneDrive*` in the
  profile), the Scoop root, the dev roots and the quarantine roots. A protected folder and anything that
  contains one is refused; things inside are allowed.
- Allowed only strictly inside the profile (top-level only for dot-folders), a dev root or a quarantine root.
- One canonical path form: `\\?\` and `/` accepted, trailing separators trimmed, drive letter upper-cased;
  `..`, `.`, empty segments, trailing dots or spaces, `:` streams, wildcards, device and NT paths refused.
  Comparison is ordinal case-insensitive after 8.3 names are expanded with `GetLongPathNameW` (the
  runner's `%TEMP%` is `C:\Users\RUNNER~1\...`; the test folder's short form `...\DEVSWE~2\GUARD-~2\AFOLDE~1`
  resolves to its long path, and the short spelling of `%LOCALAPPDATA%\Microsoft` is still protected).
- No junction or link on the way (`ReparseGuard`); a volume mounted in a folder and a cloud-provider
  folder are not links and do not block, but the walker never crosses a mount and moves are same-volume.
- The item is opened as itself with DELETE access and `GetFinalPathNameByHandleW` (volume-GUID form)
  must give back the checked path; removal and quarantine then go through that handle, so a swap
  between check and act changes nothing (proved: the file renamed away after the check is deleted, the
  decoy put at its path survives). Recycling goes through the shell by path and is re-checked just before.
- Unit and property tests: 179 unit tests, including a fuzz of 50,000 random paths per run checked
  against an independent reference model, spelling-variant invariance, every protected path and each of
  its ancestors in five spellings, and `..` anywhere.

### Quarantine (`Platform/Quarantine`)

- Used when the Recycle Bin verdict is `WouldBePermanent`, `Unknown` or `NotAllowed` (path too long).
- Location: on the profile's volume `%LOCALAPPDATA%\DevSweep\Quarantine\<id>\<name>` (inside the profile,
  inheriting its user-only permissions); on any other fixed volume `<volume root>\DevSweep Quarantine\<SID>\<id>`,
  hidden and system, like `$Recycle.Bin\<SID>`: the root is the one folder every volume has and an item
  can only be renamed within its volume; the per-user folder gets a protected ACL (user, SYSTEM,
  Administrators) on NTFS/ReFS. Removable, network and optical drives have none.
- In: a rename by handle (`SetFileInformationByHandle(FileRenameInfo)`, never replacing, never copying;
  the same semantics as `MoveFileExW` without `MOVEFILE_COPY_ALLOWED`, but on the checked handle). A
  `<id>.json` manifest is written first. Out: exact restore, missing parents recreated, refused if
  anything now exists there or the way there became a junction. `List()` gives size and age; `Empty()` /
  `Delete(id)` delete for good.

| | Result |
|---|---|
| Folder with a hard link, 2 MiB | volume free space unchanged by the move (28,562,219,008 before and after); restore gives identical bytes, files, links |
| Empty two items (8 MiB + 4 KiB) | volume freed 8,392,704 bytes = the 8,392,704 quarantined |
| Item on the exFAT volume, quarantine only on C: | refused ("No quarantine folder is set up on this item's volume"), nothing copied; with a quarantine on that volume: moved and restored |
| 300+ character path | quarantined and restored |
| Default location | `C:\Users\runneradmin\AppData\Local\DevSweep\Quarantine\<id>\file.bin`, same volume serial |

### Blockers (`FileLocks`, Restart Manager)

`RmStartSession` / `RmRegisterResources` / `RmGetList` over every file of the item (batches of 500, up to
20,000 files; Restart Manager refuses paths of 260+ characters, so those use their 8.3 form or are
reported unchecked). With a child PowerShell holding a file open (no sharing): "Close Windows PowerShell
(powershell.exe, PID 4444) first; it has files in this item open." and nothing is touched. As a
**standard user in a batch logon, `RmGetList` returns `ERROR_ACCESS_DENIED`**; the check then probes each
file with an open for DELETE, which still finds the file in use ("Close the program using ... first")
but cannot name the process. DevSweep's own handle on the item is excluded.

### Cleaner and History (`Cleaning/`)

- The Mac model, ported: a plan of (Finding, CleanAction) gives `ActionOutcome`s. `Delete` only for
  `Risk.Rebuilds`; `Trash` to the Recycle Bin when it will really keep the item, otherwise the quarantine,
  and the outcome says which; `Command` runs argv with no shell, a time limit (process tree killed) and
  captured output; `Manual` changes nothing. Named blocker processes are re-checked first; every path
  goes through the guard and the whole action is refused if any path is refused (nothing changed).
- History: `%LOCALAPPDATA%\DevSweep\history.json`, source-generated JSON, atomic writes (temp file
  written through, then `ReplaceFileW` / `MoveFileExW`); an unreadable file is set aside, never
  overwritten. Each item records where it went: the Recycle Bin `$R` path and its `$I` record, or the
  quarantine path and ID. Restore from the Recycle Bin reads `$Recycle.Bin\<SID>\$I*` (format v1 and v2),
  renames `$R` back (same volume, no copy) and removes `$I`.
- Freed-space reconciliation after every clean (`GetDiskFreeSpaceExW` before and after, shown vs expected
  vs freed, tolerance 1% or 10 MB, recorded in the outcome and History). The Recycle Bin and the quarantine
  free nothing until emptied, so their expected value is 0.

| | Result |
|---|---|
| Delete a 64 MiB cache (with a read-only file and a junction to outside) | shown 67,112,960, expected 67,112,960, volume freed 67,112,960 (difference 0); junction target kept |
| Trash 256 KiB to the Recycle Bin, then History restore | landed as `C:\$Recycle.Bin\<SID>\$RX292OH.msi`; restored byte-identical, `$R` and `$I` gone; free space unchanged (expected 0) |
| Trash 3 MiB with a 1 MiB bin limit / with an unknown limit | quarantine, with the reason recorded; restored from History |
| Command | `findstr` with quotes, `&` and `|` in one argument passed literally; `ping -n 30` stopped at its 2 s limit; a missing program reported |

### Administrator vs standard user

`eng/run-as-standard-user.ps1` creates a local account in `Users` only (token: Medium mandatory level,
no admin group), copies the built suite, runs the test executable through a one-off scheduled task with a
password logon (works from CI's non-interactive session, where `Start-Process -Credential` does not),
prints the token, the results and every test's output, and fails the job on any failure.

| | Administrator | Standard user |
|---|---|---|
| Accuracy suite | 65 passed, 0 skipped | 60 passed, 5 skipped, 0 failed |
| Virtual disk (exFAT fallback, mount point, cross-volume quarantine; 4 tests) | run | skipped: diskpart needs an administrator |
| Redirected Desktop | run (`SHSetKnownFolderPath`, restored after) | skipped: only with `CI=true`, which the scheduled task does not inherit |
| Restart Manager | names the process | `RmGetList` access denied; the in-use file is still found by the probe, unnamed |
| Recycle Bin size limit | BitBucket `MaxCapacity` 10,194,255,872 bytes | none recorded for a brand-new account until the shell first creates its bin: verdict `Unknown`, so DevSweep would quarantine rather than guess; after the first recycle the same limit appears |
| Benchmark, 20,000 files (run [41806575941](https://github.com/karuneshpalekar/DevSweep/actions/runs/41806575941)) | M0 337 ms, v2 398 ms, v2 no-streams 145 ms | M0 338 ms, v2 396 ms, v2 no-streams 145 ms |
| Delete 64 MiB, freed-space reconciliation | difference 0 | difference 0 |
| Cloud Filter sync root, symlinks, Recycle Bin round trip, quarantine, short names | all run | all run |

## M2: rules engine and inventory

Everything below is proved by `DevSweep.Core.Tests` (pure logic, fake hives and fake
machines) and `DevSweep.Accuracy` (a whole fixture machine on real NTFS), as the runner's
administrator and again as a standard user. CI numbers are at the end of this section.

### Rule packs (`Rules/`, `rules/*.yml`)

Same schema as the Mac app: `id`, `title`, `category`, `risk`, `detector` (`kind` plus the
detector's own options), `actions` (`delete`, `trash`, `command`, `manual` with `label`,
`command`, `detail`), `explain` (`what`, `why`, `ifDeleted` required; `wontLose`, `before`,
`undo`, `better`), `blockers` (process names) and `minSizeMB` (10^6 bytes, default 1).
Windows categories added: `dotnet`, `visualStudio`, `wsl`, `windows` (Xcode dropped).

- **YAML** is read with YamlDotNet's *parser* only (the event stream) into a small node tree,
  and mapped to rules by hand (`OptionReader`). No reflection-based deserialiser, so the engine
  stays trim and Native AOT clean (the ILLink/AOT analyzers run on Core in the build; the CLI is
  AOT-published in CI), and every error has a line and column.
- **Validation** (each problem reported, the pack skipped, other packs still load): unknown keys
  anywhere (a typo never silently changes a rule), unknown category, risk, action kind or detector
  kind (the message lists the known ones), missing explanation fields, `delete` on anything but
  `risk: rebuilds`, a `command`/`manual` action without a command, duplicate ids, invalid YAML,
  and paths: every path must start with a named root (`{LocalAppData}\...`, `~` is
  `{Profile}`), the root must exist, and `.`, `..`, `:`, `**` and stray braces are refused.
  Each detector checks its own options (types, ranges, regex groups, allowed roots).
- **Loading**: bundled packs are embedded in `DevSweep.Core` (`DevSweep.Rules.<file>.yml`), then
  `%LOCALAPPDATA%\DevSweep\Rules\*.yml|*.yaml`, each in file-name order. A user rule with a
  bundled id replaces it *in place* (so claim order is kept); a pack with any error is reported
  (`RuleSet.Errors`, `ScanReport.RuleErrors`) and skipped.
- **Templates**: `{{key}}` with the Mac semantics (spaces inside ignored, unknown key empty,
  unclosed `{{` left as written). Facts every finding has: `size`, `count`, `path`, `title`, plus
  the detector's (`name`, `days`, `key`, `version`, `newest`, `project`, `reinstall`, `app`,
  `places`, `sources`...) and, for `paths` rules, each named root used (`{{npmCache}}`).

### Named locations (`Locations/`)

Rules never hold drive letters or user names. Roots are resolved once per scan
(`LocationRegistry`), and each answer says where it came from (`ResolvedLocation.Describe()`
goes into the finding's "What was checked" and `scan --explain`).

| Root | How (first answer wins, in the tool's own order) |
|---|---|
| `{Profile}` `{LocalAppData}` `{RoamingAppData}` `{LocalLow}` `{ProgramData}` `{Downloads}` `{Desktop}` `{Documents}` `{Programs}` `{CommonPrograms}` `{ProgramFiles}` `{ProgramFilesX86}` `{UserProgramFiles}` | `SHGetKnownFolderPath` (redirection included) |
| `{Temp}` | `GetTempPath` (TMP, then TEMP) |
| `{npmCache}` | `npm_config_cache`; `cache=` in the user npmrc (`NPM_CONFIG_USERCONFIG` or `~\.npmrc`); in the global npmrc (`NPM_CONFIG_GLOBALCONFIG` or `<prefix>\etc\npmrc`, prefix `NPM_CONFIG_PREFIX` or `%APPDATA%\npm`); `%LOCALAPPDATA%\npm-cache`. `npm config get` is never run. |
| `{pnpmStore}` | `npm_config_store_dir`; `store-dir` in `%LOCALAPPDATA%\pnpm\config\rc`, then `~\.npmrc`; `%PNPM_HOME%\store`; `%LOCALAPPDATA%\pnpm\store` |
| `{yarnCache}` | `YARN_CACHE_FOLDER`; `cache-folder` in `~\.yarnrc`; `%LOCALAPPDATA%\Yarn\Cache` |
| `{pipCache}` | `PIP_CACHE_DIR`; `cache-dir` in `[global]` of `PIP_CONFIG_FILE`, `%APPDATA%\pip\pip.ini`, `~\pip\pip.ini`, `%ProgramData%\pip\pip.ini`; `%LOCALAPPDATA%\pip\Cache` |
| `{uvCache}` | `UV_CACHE_DIR`; `cache-dir` in `%APPDATA%\uv\uv.toml`; `%LOCALAPPDATA%\uv\cache` |
| `{nugetPackages}` | `NUGET_PACKAGES`; `globalPackagesFolder` in `%APPDATA%\NuGet\NuGet.Config` (relative to the file); `~\.nuget\packages` |
| `{nugetHttpCache}` | `NUGET_HTTP_CACHE_PATH`; `%LOCALAPPDATA%\NuGet\v3-cache` |
| `{gradleHome}` | `-Dgradle.user.home=` in `GRADLE_OPTS`; `GRADLE_USER_HOME`; `~\.gradle` |
| `{mavenRepo}` | `-Dmaven.repo.local=` in `MAVEN_OPTS`; `localRepository` in `~\.m2\settings.xml`, then `%MAVEN_HOME%\conf\settings.xml` (`${user.home}`, `${env.X}` expanded); `~\.m2\repository` |
| `{cargoHome}` | `CARGO_HOME`; `~\.cargo` |
| `{goModCache}` | `GOMODCACHE`; `GOMODCACHE` in the go env file (`GOENV` or `%APPDATA%\go\env`); first `GOPATH` entry (variable, then env file) + `pkg\mod`; `~\go\pkg\mod` |
| `{androidSdk}` | `ANDROID_HOME`; `ANDROID_SDK_ROOT`; `%LOCALAPPDATA%\Android\Sdk` |
| `{hfHome}` / `{hfHubCache}` | `HF_HOME`, `XDG_CACHE_HOME\huggingface`, `~\.cache\huggingface` / `HF_HUB_CACHE`, `HUGGINGFACE_HUB_CACHE`, `{hfHome}\hub` |
| `{scoop}` / `{scoopGlobal}` | `SCOOP` / `SCOOP_GLOBAL`; `root_path` / `global_path` in `~\.config\scoop\config.json`; `~\scoop` / `%ProgramData%\scoop` |
| `{chocolatey}` | `ChocolateyInstall`; `%ProgramData%\chocolatey` |
| `{wingetPackages}` / `{wingetMachinePackages}` | `installBehavior.portablePackageUserRoot` / `...MachineRoot` in winget's settings.json (comments allowed); `%LOCALAPPDATA%\Microsoft\WinGet\Packages` / `%ProgramFiles%\WinGet\Packages` |

Config values are expanded (`%VAR%`, `${VAR}`, `~`); a value that is not a full path is not
used (and the detail says so). Where a tool reads its variable before its config file (npm,
pip, NuGet, Go, uv), that order is kept: accuracy means the folder the tool really uses.

### Installed-apps inventory (`Inventory/`, PLAN 4.3)

Twelve sources, run in parallel, each timed and reported (`SourceReport`: count, where it
looked, problems):

| Source | Read from |
|---|---|
| `UninstallMachine64` / `UninstallMachine32` / `UninstallUser64` / `UninstallUser32` | `SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall` in HKLM and HKCU, 64- and 32-bit views; every entry with a DisplayName (system components and updates included); product code (MSI), publisher, version, install location, DisplayIcon program, `WinGetPackageIdentifier` |
| `StorePackages` | MSIX/Store packages registered for the user: `HKCU\Software\Classes\Local Settings\...\AppModel\Repository\Packages` (what `PackageManager.FindPackagesForUser` reads; read directly so no WinRT interop is needed and AOT stays clean); package family name from the full name |
| `Scoop` | `{scoop}\apps\*`, `{scoopGlobal}\apps\*` (the `current` link is never followed) |
| `Chocolatey` | `{chocolatey}\lib\<id>` with title, version and authors from its `.nuspec` |
| `Winget` | portable packages in `{wingetPackages}` / `{wingetMachinePackages}` (`<Id>_<Source>`); winget's MSI/EXE/MSIX installs are already in the Uninstall keys and the package repository, so winget is never run |
| `AppPaths` | `App Paths` in HKLM (both views) and HKCU, only when the program exists |
| `StartMenu` | `.lnk` files in `{Programs}` and `{CommonPrograms}` (four levels), read by a managed [MS-SHLLINK] parser (`ShellLink`: LinkInfo local path, environment-variable target, relative path; no COM, AOT safe). A shortcut whose target is gone does not count; an MSI advertised shortcut gives its product code (`MsiGetShortcutTargetW`) |
| `ProgramFiles` | non-empty folders (vendor and product level) in `{ProgramFiles}`, `{ProgramFilesX86}`, `{UserProgramFiles}` |
| `RunningProcesses` | process names (an app in use is never gone) |

`AppInventory.IsInstalled(AppHint)` returns an `InstallMatch`: the state, **every source
checked** (with its count and completeness), and each record that matched with the hint that
matched (name by whole leading words, publisher, product code, package family, package id,
program file name, install folder). States: `Installed` (any source lists it), `NotInstalled`
(every source was read completely and none lists it) and `Unknown` (nothing lists it but a source
could not be read completely, is missing where Windows always has it, e.g. HKLM Uninstall or the
package repository, or was turned off by a flag). Only `NotInstalled` may ever lead to a leftover.
`Apps` merges records of one app across sources (product code, package family, package id,
install location, normalised name).

### Detectors (`Detectors/`)

| Kind | Options | Notes |
|---|---|---|
| `paths` | `paths` (required), `groupEach`, `olderThanDays`, `exclude` | wildcards `*`, `?`, `[...]`, `[!...]` per segment, case-insensitive; every folder on the way must be an ordinary folder (a junction, symlink or cloud folder ends the branch and is reported); matches that are links or cloud placeholders are skipped. `olderThanDays` uses the newest write *or creation* time of the item and everything inside (a copied file keeps its old write time); an item whose age cannot be read completely is left alone |
| `versionedSiblings` | `parents`, `pattern` (with `(?<version>)`, optional `(?<key>)`), `keep`, `groupEach` | numeric, part-by-part compare (`2024.10` > `2024.9`); one family per key across all parents |
| `staleProjectArtifacts` | `roots` (Settings' project folders replace them), `names`, `staleDays`, `maxDepth` | node_modules (package.json), .venv/venv (Python markers *and* `pyvenv.cfg` inside), bin+obj (`*.csproj/fsproj/vbproj`, and `Debug`/`Release` or `project.assets.json` inside), target (Cargo.toml with `CACHEDIR.TAG`/debug/release, or pom.xml with Maven output), .gradle. Last activity = git HEAD/index of the nearest repository (worktrees too) and the newest *file* in the project, never the artifact folders or folder times; a project too big or unreadable to judge is left alone. Links never entered |
| `orphanedAppData` | `knownApps`: `name`, `names`, `publishers`, `productCodes`, `packageFamilies`, `packageIds`, `exes`, `folders`, `paths` (only under AppData, LocalLow, ProgramData or the profile), `note` | only listed apps; only `NotInstalled`; not when any of the app's folders holds an installed program (an inventory install location or program inside it); the finding lists every source checked ("Not in ... (N apps listed)") |

### Scanner (`Scanning/`)

`Scanner.ScanAsync` (or `DevSweepEngine.ScanAsync`): every rule's check runs on a worker thread
(at most `MaxParallelism` at once) under `CheckTimeout` (default 90 s; a slow check is cancelled
and reported `TimedOut`, a throwing one `Failed`, the scan goes on). Progress events
(`IProgress<ScanProgress>`) for each check starting and finishing and each item measured. A path
belongs to the first rule that claims it (paths inside a claimed folder are dropped). Items are
measured in parallel under `MeasureTimeout` (partial sizes keep what was counted and say "at
least"). Findings get their facts, rendered explanation, actions with commands filled in, running
blockers, and the safety guard's path verdict (a path the guard refuses loses its Delete and
Trash actions). Totals count nothing twice: a file hard-linked into several paths of one finding
counts once and is freeable; one hard-linked into several findings counts once in
`ScanReport.TotalBytes` (`SharedBetweenFindingsBytes`, and each finding's
`SharedWithOtherFindingsBytes`); a finding inside another's folder counts once (`NestedBytes`).
`ScanReport` (the Mac report plus Windows detail): per check id, title, category, kind, outcome,
seconds, measure seconds, found, partial sizes, folders not readable, locations resolved, notes,
error; plus totals, timeouts, inventory sources, rule errors and what flags turned off.

**Walker policy.** `ScanOptions.Mode = SizeMode.Overview` (the default, `devsweep scan`):
alternate data streams are not counted, so files are measured by name with no handle (fast,
Defender-friendly); every finding carries `Measurement = Overview`. `SizeMode.Exact`
(`--exact`): streams counted. Tool-reported sizes are `Reported`.

### Extension points (for M3a, M3b, M3c and M4)

- **Exact re-measure (M4).** Before Review shows a size and before the cleaner runs, call
  `new FindingRemeasurer(rules: id => ruleSet.Rules.FirstOrDefault(r => r.Id == id)).RemeasureAsync(finding, timeLimit, ct)`
  for every finding with `Measurement == SizeMeasurement.Overview` (or always: on an exact one it
  refreshes). It walks every path with streams on, returns the finding with `Size`, `PathSizes`,
  `FreeableBytes`, `Files`, `Confidence`, `Measurement = Exact`, the `size` fact and (given the
  rule) the explanation re-rendered; vanished paths are dropped. `Reported` findings are returned unchanged.
- **Modules and flags (all).** A place is an `IDevSweepModule` (`Id`, `Title`, `EnabledByDefault`,
  `Register(EngineBuilder)`); it registers `AddDetector`, `AddLocation`, `AddInventoryCollector`,
  `AddRulePacks(() => EmbeddedRulePacks.From(assembly))` and `AddService<T>` (read back with
  `engine.Services<T>()`). `DevSweepEngine.CreateDefault(flags)` registers `locations`,
  `inventory` and `cleanup` (`BuiltInModules.All`); M3b/M3c add `HealthModule`/`ProjectsModule`
  there (on by default since 0.1.1; `-module:health` / `-module:projects` turn them off). Flags (`FeatureFlags`) come from
  `%LOCALAPPDATA%\DevSweep\features.json` (`{"disabled": [...], "enabled": [...]}`) and the
  `DEVSWEEP_FEATURES` variable (`"-category:leftovers +module:health"`): `module:<id>`,
  `detector:<kind>` (its rules still validate, they do not run), `category:<yamlName>`,
  `rule:<id>`, `inventory:<Source>` (then nothing is ever a leftover). `engine.Disabled` and
  `ScanReport.Disabled` list what is off.
- **A detector (M3a).** A class deriving from `Detector<TOptions>`: `Kind`; `BindOptions(OptionReader)`
  reads every option with `Paths`, `TextList`, `Text`, `Number`, `Flag`, `Pattern`, `Mappings`
  (errors reported with line numbers; unread keys are reported as unknown); `Detect(DetectorRun, TOptions)`
  returns `Candidate`s (key, paths or a tool-reported `Size`, facts, checks, optional title,
  subtitle, actions, risk). Use `run.Expand(template)` for rule paths (wildcards, no links),
  `FileProbe` for metadata-only listing, `ItemAge`, `run.Context.Inventory` / `Locations` /
  `Processes` / `Now`, `run.Denied(path)` and `run.Note(text)`; honour `run.CancellationToken`.
  Register it in a module. Run external tools only with a time limit and never through a shell
  (npm, pnpm and yarn are `.cmd` scripts, so they cannot be run without one: show them as `manual`).
- **A location (M3a/M3b).** A class deriving from `LocationResolver` with `Name` (the `{root}`),
  `Description`, and `Resolve(ResolutionTrail t)` returning e.g.
  `t.Variable("X") ?? t.Config(file, "key", text => ConfigText.Ini(...)) ?? t.Default("LocalAppData", "Tool")`
  in the tool's own order; `ConfigText` reads INI/npmrc, KEY=VALUE, TOML, .yarnrc, NuGet.Config,
  Maven XML and JSON-with-comments. Register with `AddLocation`; a later resolver with the same name replaces one.
- **A rule pack (M3a).** A `.yml` in `windows/rules` (embedded automatically by the Core project)
  or in another module's assembly as `DevSweep.Rules.<name>.yml`. File-name order is claim order:
  specific rules before general ones, leftovers last (`90-`). Every rule needs a fixture test
  (see `tests/DevSweep.Accuracy/Rules/BundledRuleTests.cs` and `MachineFixture`, a whole machine in
  a fixture folder with a fake registry); `devsweep rules validate` checks a pack.
- **An inventory source (M3b).** An `IInventoryCollector` (`Source`, `Collect(CollectorRun)`:
  throw when the source cannot be read at all, `run.Problem(...)` for anything partly unreadable,
  `run.Looked(...)` for what was read). A new `InventorySource` value needs a title in `InventorySources`.
- **Test doubles.** `FixedEnvironment` (variables, Known Folders, temp, in-memory or real config
  files; `UnderRoot(folder)` builds a whole profile), `InMemoryRegistry` (hives per view, `Deny`
  for unreadable keys), `FixedProcesses`, and `IItemMeasurer` for scans without the walker.

### Decisions and deviations

- YAML: YamlDotNet's parser with a hand-written mapper instead of its static (source-generated)
  serializer context: it gives line-numbered errors for every schema problem and never touches
  reflection, so no trim/AOT exceptions are needed.
- MSIX: read from the per-user package repository in the registry, not WinRT `PackageManager`
  (no CsWinRT projection in an AOT engine). A missing repository key makes the source incomplete.
- winget: no `winget` process and no read of its SQLite state: its installs are already in the
  Uninstall keys (MSI/EXE, with `WinGetPackageIdentifier` for portable ones) and the package
  repository (MSIX); portable package folders are a source of their own.
- Go: the go env file is read the way `go env` reads it instead of running `go env` (same answer,
  no process, no time limit to manage).
- Start menu `.lnk`: a managed parser instead of COM `IShellLink`.
- Gradle's daemon has no process of its own name on Windows (it is `java.exe`), so the Gradle rule
  has no blocker; the cleaner's Restart Manager check still finds files in use.

### Numbers from CI

CI run [41842008632](https://github.com/karuneshpalekar/DevSweep/actions/runs/41842008632)
(`windows-latest`, NTFS, 4 KiB clusters): unit tests 306 passed; accuracy suite 96 passed, 0
skipped as administrator; 91 passed and the same 5 M1 skips (virtual disks need an
administrator; the Desktop redirect only runs with `CI=true`) as a fresh standard user.
Native AOT `devsweep.exe`: 8,837,632 bytes, no trim or AOT warnings.

**Installed-apps inventory on the runner** (`devsweep inventory`, and `InventorySmokeTests`):

| Source | Administrator | Standard user (new account) |
|---|---:|---:|
| Uninstall HKLM 64-bit | 249 | 249 |
| Uninstall HKLM 32-bit | 179 | 179 |
| Uninstall HKCU 64 / 32-bit | 0 / 0 | 0 / 0 |
| Store and MSIX packages | 48 | **incomplete**: the account never logged on interactively, so it has no package repository yet; every leftover is then "unknown", never "gone" |
| Scoop / winget portable | 0 / 0 | 0 / 0 |
| Chocolatey | 45 | 45 |
| App Paths (program exists) | 43 | 40 |
| Start menu shortcuts (target exists) | 161 | 161 |
| Program Files folders | 377 | 351 |
| Running programs | 57 | 59 |
| **Merged** | 837 apps from 1,159 records | 767 apps from 1,084 records |

Every source but the standard user's package repository was read completely. `IsInstalled`
for Git: Installed, from the HKLM Uninstall key, four Start menu shortcuts and its Program Files
folder; for a made-up app: NotInstalled (administrator), Unknown (standard user, because of the
package repository). Slowest sources: Start menu (129 ms) and App Paths (66 ms).

**Rules, on the fixture machine** (`BundledRuleTests`, exact sizes = allocation): npm cache
62,914,560 bytes at the default and, with a `.npmrc`, at the folder it names (the default one
ignored); pip 62,914,560 (not shown at 41.9 MB, under its 50 MB limit); Gradle 545,259,520 via
`GRADLE_USER_HOME`; NuGet HTTP cache 53,477,376; `%TEMP%`: the old file and the old folder
(60 MiB) offered, the new file and the old-looking folder with a new file inside left alone;
JetBrains: IntelliJIdea 2024.1 (Roaming + Local, 25,165,824) and 2024.9 offered, 2024.10 and
Rider kept; stale projects: `node_modules in old-web` (git HEAD old, npm wrote into node_modules
today) and `bin and obj in OldLib` (62,914,560) offered; a fresh project, one with a commit
today, a `bin` of scripts and a `node_modules` junction left alone; leftovers: Postman offered
with 12 "Not in ..." lines, Slack (installed) not.

**Leftover gate** (`LeftoverGateTests`): eleven apps installed one per source (HKLM 64 by product
code, HKLM 32, HKCU, an MSIX family, Scoop, Chocolatey by nuspec title, winget portable, App
Paths, a real `.lnk` written by Windows, a Program Files folder, a running process), each with
data in Roaming, Local and ProgramData: **0 false leftovers**; the uninstalled app is offered
(3 places, every source listed); with the 32-bit Uninstall key unreadable, or the Start menu
source turned off, nothing is offered and the report says why; an app whose folder holds another
installed program is left alone. The gate caught a real bug on its first run (the nuspec reader
skipped the title, so a Chocolatey app's data was offered as a leftover); fixed before merge.

**Totals** (`ScanAccuracyTests`, real walker): a store (10 MiB) and a project (11 MiB) sharing an
8 MiB hard-linked file: store `SharedLinks`, freeable 2 MiB; scan total 13,631,488 bytes (21 MiB
less the 8 MiB counted once), `SharedBetweenFindingsBytes` 8,388,608. Two paths of one finding
sharing a file: 4 MiB, all freeable. A file with a 1 MiB stream: overview 2,097,152, exact
re-measure 3,145,728 (`Measurement = Exact`).

**Golden scan** (`golden-scan-windows-latest` artifact): as administrator, 8 checks, 1 finding
(NuGet HTTP cache, 222,639,384 bytes overview, the same 212 MB exact), under a second; the npm
cache was resolved from the runner's own global npmrc (`C:\npm\cache`, "from cache in
C:\npm\prefix\etc\npmrc"). As the standard user: 8 checks, 0 findings. A broken pack is rejected
by `rules validate` with 4 line-numbered problems.

### Known gaps (for M3 and M7)

- The PLAN 6 reference machines (winget/VS/WSL, Scoop/Docker, Chocolatey/JetBrains/OneDrive)
  are not available to a milestone run; the CI runner is the only real machine so far.
- `versionedSiblings` keeps the newest version only by number; JetBrains IDEs installed side by
  side are not yet checked against the inventory (M3a: add an inventory guard).
- Projects inside OneDrive (cloud folders) are not looked into by the detectors.
- A brand-new account without a package repository makes every leftover "unknown" (by design).
- A hard-linked file inside a finding that is itself inside another finding's folder is subtracted
  twice from the scan total (rare: claims normally prevent nesting); the per-finding sizes are right.

## Milestone docs

- [M3a: Windows rule packs](docs/m3a-rules.md)
- [M3b: Health (runtimes, security, ports, alerts)](docs/m3b-health.md)
- [M3c: Projects (git safety, GitHub accounts, downloads, cleanup)](docs/m3c-projects.md)
- [M4: WinUI 3 app](docs/m4-app.md)
- [M5: tray, scheduled scans, alerts, updates](docs/m5-tray.md)
- [M6: Packaging and release (installer, portable zip, versioning)](docs/m6-packaging.md)
- [M4b: 0.1.1 polish (real logo, every place in the navigation, theme button)](docs/m4b-polish.md)
- [M7: accuracy sign-off (checklist and the Verify-DevSweep.ps1 kit)](docs/m7-accuracy-signoff.md)
- [P0: design system and screenshot branch](docs/p0-design-system.md), [parity checklist](docs/parity-checklist.md)
- [P2: Health parity (tools list and panel, package-manager report, security and ports actions)](docs/p2-health.md)
- [P1: Projects parity (filters, search, panel, sheets, deep search, WSL, editors)](docs/p1-projects.md)
- [P4: polish and parity of Clean up, Review, History, Projects, Health (pinned panel footers, Quit buttons, contrast check)](docs/p4-polish.md)
- [P3: Settings, Home, sidebar, tray flyout parity](docs/p3-settings-home.md)
