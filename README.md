<p align="center"><img src="docs/icon.png" alt="DevSweep app icon" width="128"></p>

# DevSweep

**A disk cleaner for developers, on Mac and Windows, that explains every item before it goes.**

Free and open source (MIT). In beta on both. **[See the website](https://devsweep-tawny.vercel.app/)**, with a two-minute video.

| | Mac | Windows |
|---|---|---|
| **Runs on** | macOS 14 or later | Windows 11 22H2 or later, x64 |
| **Install with** | Homebrew or a `.dmg` | An installer, Scoop or a portable zip |
| | [Install on a Mac](#install-on-a-mac) | [Install on Windows](#install-on-windows) |

<p align="center">
  <img alt="DevSweep on a Mac: scan, explain, review, projects, health" src="docs/demo.gif" width="90%">
</p>

Developer computers fill up with things no general cleaner understands: Android
system images no emulator uses, Kotlin/Native compilers from projects you
finished a year ago, settings from three Android Studio versions back, npm and
Gradle caches, worktrees your AI IDE left behind, and files from apps you
removed long ago. DevSweep finds them, tells you what each one is, what was
checked, and exactly what happens if you remove it.

- **Explains everything.** Every item has a panel: what it is, what was checked on your computer, what you won't lose, and how to undo it.
- **Reversible.** Things that matter go to the Trash (on Windows, the Recycle Bin or DevSweep's own quarantine) and can be restored from History. Nothing is cleaned without a review step.
- **Built for developers.** Caches, old IDE and SDK versions, Docker, simulators, WSL disks, project dependencies, secrets in plain text, open ports, and end-of-life tools.
- **Private.** No account, no telemetry. The only network requests are public support dates and a daily check for a new release (you can turn it off).

<p align="center">
  <img alt="DevSweep Home in light mode" src="docs/screenshots/home-light.png" width="49%">
  <img alt="DevSweep Home in dark mode" src="docs/screenshots/home-dark.png" width="49%">
</p>

## Install

### Install on a Mac

**With Homebrew.** It opens normally, with no extra steps:

```bash
brew install --cask karuneshpalekar/tap/devsweep
```

Update with `brew upgrade --cask devsweep`.

**Or with the download:**

1. Get `DevSweep-<version>.dmg` from [Releases](https://github.com/karuneshpalekar/DevSweep/releases). Mac releases are tagged `v<version>`.
2. Open it and drag DevSweep to Applications.
3. Allow it once. Downloaded copies aren't notarized by Apple (that needs a paid developer account), so macOS stops it the first time:
   - **macOS 15 or later:** try to open it, then click **Open Anyway** in System Settings, Privacy & Security.
   - **macOS 14:** right-click DevSweep in Applications, choose **Open**, then **Open** again.
   - **Or in Terminal:** `xattr -dr com.apple.quarantine /Applications/DevSweep.app`

For complete results, give DevSweep **Full Disk Access** (System Settings,
Privacy & Security). Without it macOS hides some app folders.

### Install on Windows

**With Scoop:**

```powershell
scoop install https://raw.githubusercontent.com/karuneshpalekar/DevSweep/main/windows/scoop/devsweep.json
```

**Or with the installer:**

1. Get `DevSweep-<version>-win-x64-setup.exe` from [Releases](https://github.com/karuneshpalekar/DevSweep/releases). Windows releases are tagged `windows-v<version>`.
2. Run it. It installs just for you, so it doesn't ask for an administrator.
3. If you see "Windows protected your PC", click **More info**, then **Run anyway**. DevSweep isn't code-signed yet, so SmartScreen doesn't recognise it.

To update, run a newer installer over the old one. It keeps your data.

**Or without installing:** get `DevSweep-<version>-win-x64-portable.zip` from the
same release. Right-click it, choose Properties and tick **Unblock**, then extract it and run `DevSweep.exe`.

### Check a download first

Compare the result with the checksum on the release page: the `.sha256` file for
Mac, `SHA256SUMS.txt` for Windows.

```bash
shasum -a 256 ~/Downloads/DevSweep-<version>.dmg
```

```powershell
Get-FileHash "$HOME\Downloads\DevSweep-<version>-win-x64-setup.exe"
```

## Four places, nothing more

DevSweep keeps the window simple: **Home**, **Clean up**, **Projects** and
**Health**, plus History and Settings. Light and dark mode follow your computer, or
pick one in Settings. Both apps have the same places. The screenshots below are
from the Mac app, in light mode.

| | |
|---|---|
| **Home.** Free space, what can be cleaned, what grew or appeared since last week, and the few things that need attention. | ![Home, light](docs/screenshots/home-light.png) |
| **Clean up.** Everything that can go, filtered by kind (caches, old versions, leftovers, project dependencies) and grouped by risk. The ⓘ panel explains each item: what it is, what was checked on your Mac, what you won't lose, and a better option when there is one. | ![Clean up, light](docs/screenshots/cleanup-light.png) |
| **Projects.** Your repos on this Mac and on GitHub, across every account you're signed in to. Each one says whether it's safe to remove (commits not pushed, uncommitted changes, stashes) before it can leave your Mac, and anything on GitHub downloads again on demand. | ![Projects, light](docs/screenshots/projects-light.png) |
| **Projects: Cleanup.** Local copies you haven't opened in a while (1 week to 3 months, you choose), with what removing them would free. Fully backed-up ones are marked safe to remove, one by one or all at once. | ![Cleanup, light](docs/screenshots/idle-light.png) |
| **Projects: Accounts.** Every GitHub account you're signed in to, what it has on this Mac, and the name and email its commits use. Clones from accounts you're not signed in to are listed too. | ![Accounts, light](docs/screenshots/accounts-light.png) |
| **Projects: Activity.** A running trail of downloads, removals, publishes, pushes and account changes, with timestamps. | ![Activity, light](docs/screenshots/activity-light.png) |
| **Review before anything changes.** Items are grouped by what will actually happen, and apps that must quit first are flagged. | ![Review, light](docs/screenshots/review-light.png) |
| **Health: Security.** Recovery codes, private keys, cloud keys, password exports and `.env` files that git would commit. Recognised by name and shape; the secrets themselves are never read into DevSweep. | ![Security, light](docs/screenshots/security-light.png) |
| **Health: Tools and versions.** Every install of 12 languages and databases, which one your shell runs, whether it's still supported, and what your projects ask for, with fixes you can run in Terminal. | ![Tools and versions, light](docs/screenshots/health-light.png) |
| **Health: Ports.** What's listening, which project it belongs to, and whether other devices on your network can reach it. | ![Ports, light](docs/screenshots/ports-light.png) |
| **History and undo.** Everything DevSweep changed, with Restore for anything still in the Trash. | |
| **First launch.** What DevSweep looks at, what it never does, and the permissions macOS may ask for. | ![Welcome, light](docs/screenshots/welcome-light.png) |
| **Settings and menu bar.** One page: appearance, open at login, scheduled scans and alerts (nothing is ever cleaned automatically), GitHub accounts, project folders, ignored items and permissions; space, alerts and recent projects at a glance from the menu bar. | <img alt="Settings" src="docs/screenshots/settings-light.png" width="420"> <img alt="Menu bar" src="docs/screenshots/menubar-light.png" width="280"> |

## How it behaves

This is written for the Mac app. On Windows, read the Recycle Bin or DevSweep's
quarantine for the Trash, and your user folder for your home folder.

- **Scanning never changes anything.** You pick items, review them, and
  confirm. The review sheet shows the exact commands that will run.
- **Everything is explained.** Each item has an ⓘ panel: what it is, why it
  was flagged, what was checked on your Mac, what happens if you clean it,
  what you won't lose, and how to undo it.
- **Explains before it asks.** The first launch says what DevSweep looks at
  and which permission prompts macOS may show, before the first scan.
- **Reversible by default.** Anything that could matter goes to the Trash
  and can be restored from History. Only things that rebuild on their own
  (caches) are deleted outright, using the tool's own command where there is
  one (`npm cache clean`, `pip cache purge`, `xcrun simctl`...).
- **Risk decides the options.** Items are labelled *Rebuilds itself*, *Old
  version*, *Leftover from a removed app*, *Holds your data* or *Needs
  admin*. Things that hold data never get a plain delete; things outside your
  home folder are shown as commands for you to run.
- **A hard safety net.** Whatever a rule says, DevSweep refuses to remove
  anything outside your home folder, top-level visible folders, or
  protected folders like `~/Library` and `~/.ssh`.
- **No AI and no network needed** for scanning and cleaning. The only
  requests are public support dates from endoflife.date and, if you leave it
  on, one daily check of GitHub for a newer DevSweep. Neither sends anything
  about your Mac. Turn the update check off in Settings, Updates.
- **Tells you about updates.** A card appears in the sidebar when a new
  release is out. Homebrew installs update with one click in Terminal; others
  open the release page.

## What it finds

### On both

| Area | Examples |
|---|---|
| Package caches | npm, npx, pnpm, Yarn, Bun, pip, uv, Poetry, conda, Gradle, Go, Cargo, Composer, NuGet, Terraform, Bazel |
| Android | System images no emulator uses, emulators you no longer start, old build tools, platforms, NDKs and Gradle versions |
| Editors | Settings from older Android Studio and JetBrains versions, old VS Code and Cursor extensions, data VS Code, Cursor, Windsurf, Antigravity and Kiro keep for deleted projects |
| AI tools | Worktrees left in `.claude/worktrees`, old Claude Code and Copilot CLI versions, chat history for deleted projects, Hugging Face, Whisper and PyTorch models |
| Browsers | Chrome, Edge and Brave caches, Chrome and Edge's on-device AI models, Playwright and Puppeteer browsers |
| Projects | `node_modules`, virtual environments and build output in projects you haven't touched lately |
| Docker | Build cache, unused images, stopped containers and unused volumes, cleaned with Docker's own prune commands |
| Large files | Old installers in Downloads, and large files you haven't opened in months |
| Leftovers | Files from apps you removed, old Java versions and old Kotlin/Native compilers |

### Only on a Mac

| Area | Examples |
|---|---|
| Background services | Launch agents and daemons whose program no longer exists |
| Xcode | DerivedData, device support files, superseded simulator runtimes, unavailable simulators |
| Backups | Old or replaced iPhone and iPad backups, and Time Machine local snapshots (run in Terminal) |
| Package caches | Homebrew, CocoaPods, Swift Package Manager |

### Only on Windows

| Area | Examples |
|---|---|
| Windows | Old temporary files, crash dumps, error reports, thumbnail and shader caches, Windows Update downloads, the Recycle Bin |
| .NET and Visual Studio | Old .NET SDKs and runtimes, Visual Studio component and installer caches, ReSharper caches |
| Startup | Startup entries and scheduled tasks of apps you removed |
| WSL and Docker Desktop | The size of each virtual disk |
| Package caches | winget, Scoop and Chocolatey downloads |

## Scheduled scans and alerts

DevSweep can check in on its own, and tell you only when something matters.

- **Open at login** puts DevSweep in the menu bar (the tray on Windows) and keeps it there after you
  close its window. Scheduled scans and alerts only run while it's open.
- **Scheduled scans** run every day or week at a time you pick. They're
  read-only, like every scan. A computer that was asleep or off at the scheduled
  time scans when it wakes.
- **Alerts** (each one can be switched off): the disk is more than 70 to 95%
  full; something grew by more than 1 to 10 GB in a week; a tool you use is
  past end of life; a new file that looks like a secret appeared. Several
  problems become one notification, each is announced once, and a reminder
  comes only after 3 to 7 days if it's still there. Clicking a notification
  opens the right screen.
- Nothing is ever cleaned, moved or deleted by a scheduled scan.

## Projects

Projects replaces RepoShelf, and carries over its tabs: **Projects**,
**Cleanup**, **Accounts** and **Activity**, plus a gear that opens the
related settings.

- **Every project in one list**: repos on GitHub for each account `gh` knows,
  clones already on your Mac (found by their `origin`, wherever the folder is),
  folders with no GitHub origin, and repos you removed earlier, which stay
  listed with a Download button.
- **Safe removal.** Before a project can leave your Mac, DevSweep checks for
  commits on any branch that aren't on GitHub, uncommitted or untracked files,
  stashes and other git worktrees that depend on it. A fully backed-up project
  is marked safe to remove; for anything else it says what you'd lose and warns
  you first. Projects go to the Trash, and one that's on GitHub downloads back
  into the folder it came from. **Push**
  runs in Terminal so you see it.
- **Download with a strategy**: blobless (full history, contents on demand),
  shallow (latest commit only) or full, with a size estimate.
- **Per-account commit identity.** Set a name and email for each GitHub
  account in Settings, GitHub, and they're written into every project
  downloaded with it, so commits are attributed correctly whatever your global
  Git identity is. DevSweep warns when an account has none.
- **Accounts without switching.** It uses each account's own token, so the
  account active in your terminal never changes.
- **Publish a folder** to GitHub (private or public), after checking it for
  files that look like secrets.
- **Add any repo by URL**, for forks and team repos outside your own lists.
- **Cleanup.** Projects untouched for 1 week to 3 months (you choose, 3 weeks
  by default), biggest first, with what removing them frees. Safe ones can be
  removed one by one or all at once; the rest say what's holding them back.
- **Accounts.** Each signed-in account with its repositories, what it uses on
  this Mac, and an editable commit identity with a Save button. An Add account
  sheet saves the identity before you sign in, then opens GitHub's sign-in in
  Terminal. Clones from organisations you're not signed in to are listed.
- **Activity.** A trail of downloads, removals, publishes, pushes, added repos,
  identity changes and sign-ins. DevSweep brings over RepoShelf's existing
  trail the first time it runs.
- The menu bar lists your recent projects.

DevSweep imports what RepoShelf remembered (clone strategies, when you last
opened projects, repos you'd removed, and its activity trail) the first time
Projects loads.

From the command line: `devsweep projects`.

## Health: tools and versions

The Health section answers a different question: are the tools you rely on
still supported, and do you have too many copies of them?

- **Finds every install** of Node.js, Python (including conda environments),
  Java, PostgreSQL, Go, Ruby, PHP, Rust, the .NET SDK, Flutter, Deno and Bun,
  whoever installed it: Homebrew, nvm, fnm, Volta, asdf, mise, pyenv, uv,
  rbenv, RVM, SDKMAN, rustup, FVM, the official installers, Postgres.app,
  IDE-bundled JDKs and macOS itself.
- **Checks your projects:** reads `.nvmrc`, `package.json` engines,
  `.python-version`, `pyproject.toml`, `.ruby-version`, `go.mod`, Gradle
  toolchains, `composer.json`, `rust-toolchain` and `.tool-versions`, and
  says when a project asks for a version you don't have or one that's past
  end of life.
- **Knows which one you actually use** by asking your login shell for its
  PATH, so it can tell you when a python.org copy is shadowing Homebrew's.
- **Checks support dates** from [endoflife.date](https://endoflife.date),
  cached for a day and usable offline: release date, end of support, latest
  patch, LTS.
- **Flags** end-of-life versions, versions ending within 120 days, the same
  tool installed by several managers, missing patch releases, PostgreSQL
  servers nobody runs, deprecated or outdated Homebrew packages, and macOS
  updates.
- **Suggests fixes for the tool that owns each install** (`brew`, `nvm`,
  `pyenv`, `sdk`...). Copy them, or run them in Terminal: a window opens,
  lists the commands and waits for Return, so nothing runs unseen and `sudo`
  can ask for your password.
- **Guided PostgreSQL upgrade** for Homebrew installs: backs up every database
  with `pg_dumpall`, counts rows in every table, switches servers, restores,
  counts again and compares, and only then asks before removing the old
  version. The backup stays in `~/DevSweep Backups`.
- Apps that are part of macOS or an IDE (like macOS's own Python 3.9) are
  reported but never offered for removal.

From the command line: `devsweep runtimes` (or `--json`).

## Health: Security and Ports

- **Security** shows whether FileVault, the firewall, Gatekeeper and System
  Integrity Protection are on, and how to turn on one that isn't. DevSweep only
  reads these settings. On Windows it checks device encryption, Windows Firewall,
  virus protection, Secure Boot, User Account Control, SmartScreen and Windows
  Update instead. It also looks in Downloads, Desktop, Documents and your project folders
  for recovery codes, private keys outside `~/.ssh`, cloud service-account
  keys (even base64-encoded), AWS access-key CSVs, password-manager exports,
  and `.env` files. For `.env` files it asks git whether the file is
  committed, ignored, or one `git add .` away from being committed. Files are
  recognised by name and their first few kilobytes; secret values are never
  kept, logged or shown.
- **Ports** lists what's listening, started by you: dev servers, databases,
  Docker. It names the project folder, flags anything reachable from your
  network, and can stop a process (like Ctrl-C in its terminal).

From the command line: `devsweep security` and `devsweep ports` (or `--json`).

## Ask your coding agent

In Settings, AI coding agents, add DevSweep's skill to Claude Code or Codex
(or run `devsweep skill install`). Then ask "what's filling up my disk?" or
"is anything insecure on this computer?". The skill covers DevSweep's read-only
checks and tells the agent not to delete what they find: cleaning stays in the
app, where you review it.

## Build from source

### Mac

Requires macOS 14+, Xcode 15.3+ and [XcodeGen](https://github.com/yonaskolb/XcodeGen).

```bash
brew install xcodegen
./install.sh          # builds Release and installs to /Applications
```

Or open the project in Xcode: `./generate.sh && open DevSweep.xcodeproj`.

To sign with your own team (so the Full Disk Access grant survives
rebuilds), copy `Config/Local.xcconfig.example` to `Config/Local.xcconfig`.

### Windows

Requires the .NET 10 SDK.

```powershell
cd windows
dotnet build DevSweep.slnx -c Release
```

Tests, packaging and how the Windows engine works are in [windows/README.md](windows/README.md).

## Command line

Both apps come with the `devsweep` command. Try `devsweep scan`,
`devsweep security` or `devsweep ports`.

- **Mac:** Homebrew puts it on your PATH. Without Homebrew, it's at
  `/Applications/DevSweep.app/Contents/Helpers/devsweep-cli`.
- **Windows:** the installer and Scoop put it on your PATH. In the portable zip
  it's `scripts\devsweep.exe`.

The Mac engine is a Swift package, handy for testing rules:

```bash
cd Core
swift run devsweep scan              # read-only scan
swift run devsweep scan --explain    # include the explanation and checks
swift run devsweep scan --json
swift run devsweep history
swift test
```

## Writing rules

Rules are YAML files. The Mac app's are in `Core/Sources/DevSweepCore/Rules/`,
and the Windows app's are in `windows/rules/`. This section covers the Mac ones. You can also
drop your own packs into `~/Library/Application Support/DevSweep/Rules/`
(a rule with the same `id` overrides the bundled one).

```yaml
rules:
  - id: pip-cache
    title: pip cache
    category: packageCaches      # leftovers, ideVersions, android, xcode, toolchains,
                                 # packageCaches, browsers, projects, aiModels, backgroundServices
    risk: rebuilds               # rebuilds, oldVersion, leftover, holdsData, needsAdmin
    minSizeMB: 50
    blockers: ["SomeApp"]        # optional: apps that must be closed first
    detector:
      kind: paths
      paths: ["~/Library/Caches/pip"]
    actions:                     # first one is the default
      - kind: command
        label: Delete
        command: ["pip3", "cache", "purge"]
      - kind: delete
    explain:
      what: "Python packages pip has downloaded or built."
      why: "{{size}} of downloaded and built packages."
      ifDeleted: "The next pip install downloads packages again."
      wontLose: "Packages already installed in your environments."
```

Explanations can use `{{placeholders}}` filled from what the scan found:
`size`, `count`, `path`, plus detector-specific facts such as `version`,
`newest`, `kept`, `versions`, `app`, `level` or `project`.

Detector kinds: `paths`, `versionedSiblings` (keep the newest N of versioned
folders), `orphanedAppData`, `orphanedLaunchServices`, `androidSystemImages`,
`simulatorRuntimes`, `unavailableSimulators`, `editorExtensions`, `oldJDKs`,
`staleProjectArtifacts`. See the bundled packs for examples of each.

Good rules are conservative. If you're not sure something is safe, label it
`holdsData` and say why in `explain`.

## Releasing

This is the Mac release. Windows ships separately: see [packaging and release](windows/docs/m6-packaging.md).

Write `docs/release-notes/<version>.md`, commit, then run
`scripts/release.sh <version>`. It builds a Release, packages a DMG with a
checksum, tags the commit, publishes a GitHub release and updates the
Homebrew cask in [karuneshpalekar/homebrew-tap](https://github.com/karuneshpalekar/homebrew-tap)
(`scripts/update-tap.sh <version>` does that step on its own).

Builds are ad-hoc signed. If a **Developer ID Application** certificate and
notary credentials (`xcrun notarytool store-credentials devsweep ...`) are
in the keychain, the script signs with Developer ID and notarizes instead.

## Updating the screenshots

Debug builds of the Mac app can walk through every screen in light mode (plus a dark Home) and save
the README images. The app captures only its own windows, so no screen
recording permission is needed:

```bash
DEVSWEEP_SHOTS="$PWD/docs/screenshots" \
  build/Build/Products/Debug/DevSweep.app/Contents/MacOS/DevSweep
```

## Roadmap

- Guided upgrades for MySQL and Redis
- Running admin commands behind a single password prompt

## License

MIT
