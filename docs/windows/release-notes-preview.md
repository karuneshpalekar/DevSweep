The first preview of DevSweep for Windows. It finds what's safe to clean on a developer's PC, explains each item, and removes only what you pick. This is a pre-release: the Mac app is unchanged, and Mac users aren't offered it as an update.

Requires Windows 10 (1809) or later, 64-bit.

## Downloads

- **`DevSweep-…-windows-x64-setup.exe`:** the app. It installs for you only, in `%LOCALAPPDATA%\Programs\DevSweep`, and needs no administrator rights.
- **`DevSweep-…-windows-x64.zip`:** the same app without an installer. Unzip it anywhere and run `DevSweep.exe`.
- **`devsweep-…-windows-x64.zip`:** the command line only. Run `devsweep.exe scan --explain`.
- **`SHA256SUMS.txt`:** checksums for the files above.

The builds aren't signed yet, so Windows SmartScreen may warn the first time. Choose **More info**, then **Run anyway**.

## What it finds

- Package and language caches: npm, pnpm, Yarn, Bun, pip, uv, Poetry, NuGet, Gradle, Cargo, Go, Playwright browsers and others.
- Old JetBrains, Android Studio and Visual Studio versions, and Visual Studio's component and symbol caches.
- Editor caches for VS Code, Cursor, Windsurf and others, and data they keep for deleted projects.
- Browser caches inside each Chrome, Edge and Brave profile.
- The Android SDK's unused system images, emulators unused for 60 days or more, and old JDKs.
- Old Claude Code versions and other AI tool leftovers, and local AI models from Ollama, LM Studio and Hugging Face, which DevSweep lists but you decide on.
- Crash dumps, old logs and old temp files.
- Dependencies and build output of projects you haven't touched in a while.
- WSL and Docker disks, the hibernation file and Windows Update downloads. DevSweep never removes these itself; it shows the commands to run.

## Safety

Scanning only reads. Before removing anything, DevSweep checks each item again:

- It is still inside your user folder, and no link leads out of it.
- It isn't much bigger than when you reviewed it.
- No program has a file in it open. DevSweep renames it first, and Windows refuses that while something uses it.

Build folders with files tracked by git are never removed. Anything that might matter goes to the Recycle Bin, and History can put it back.

## Known limits

- This is the first build on real PCs; it was tested in CI on Windows Server. Some paths may be wrong for your setup. Please open an issue with what `devsweep scan --explain` shows.
- No app icon or code signing yet.
- The runtimes view ("Tool versions") is macOS-only for now.

See the [Windows guide](https://github.com/karuneshpalekar/DevSweep/blob/{{TAG}}/docs/windows/README.md) for more.
