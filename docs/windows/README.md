# DevSweep on Windows

DevSweep finds what's safe to clean on a developer's PC: package caches, old SDK and IDE versions, editor and browser caches, AI tool leftovers, idle project dependencies and build output. Every item says what it is, why it's big and what happens if it goes. Nothing changes until you review it.

Requires Windows 10 (1809) or later, 64-bit.

## Install

- **App:** run `DevSweep-<version>-windows-x64-setup.exe`. It installs for you only, in `%LOCALAPPDATA%\Programs\DevSweep`, and doesn't need administrator rights. Or unzip `DevSweep-<version>-windows-x64.zip` anywhere and run `DevSweep.exe`.
- **Command line only:** unzip `devsweep-<version>-windows-x64.zip` and run `devsweep.exe scan --explain` from that folder.

The builds aren't signed yet, so Windows SmartScreen may warn the first time. Choose **More info**, then **Run anyway**.

## How cleaning works

1. **Scan.** It only reads.
2. **Clean up.** Items are grouped from safest ("Rebuilds itself") to "Holds your data". Tick what you want removed, and open any item to see the full explanation.
3. **Review.** It shows everything once more, including programs that must be closed first. Then **Clean**.
4. **History.** Anything moved to the Recycle Bin can be put back from here.

Before removing each item, DevSweep checks it again:
- It is still there and inside your user folder.
- It doesn't lead elsewhere through a link.
- It isn't much bigger than when you reviewed it.
- No program has a file in it open. DevSweep renames it first, and Windows refuses that while something uses it.

Build folders with files tracked by git are never removed. Windows Update files, the hibernation file and WSL or Docker disks are never removed by DevSweep; it shows you the commands instead.

## Settings

- **Project folders:** where DevSweep looks for idle projects (default: `source\repos`, `Projects`, `Code`, `dev`…).
- **Folders DevSweep never scans:** nothing inside is listed, measured or cleaned.
- **Ignored items:** things you told it to always leave out.

These are stored in `%LOCALAPPDATA%\DevSweep`, which the command line reads too. Useful commands:

```
devsweep scan --explain
devsweep exclude D:\work\client
devsweep project-folders --set C:\Users\me\source\repos C:\Users\me\Code
devsweep history
devsweep restore <history-id>
```
