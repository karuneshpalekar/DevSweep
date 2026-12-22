# DevSweep for Windows: next release (draft)

Draft notes for the next Windows release. Each milestone adds its own section; rename to `<version>.md` when releasing.

## Is this PC protected? (P23)

- **Health, Security now shows whether Windows' own protections are on:** device encryption (BitLocker) on the
  system drive, Windows Firewall for the kind of network you're on, virus protection (Microsoft Defender or the
  antivirus registered with Windows Security), Secure Boot, User Account Control, SmartScreen for apps and files, and
  whether Windows Update installed anything in the last 60 days. Each says why it matters and how to turn it on, with
  a button that opens the right page of Settings or Windows Security.
- DevSweep only reads these settings. It never changes them and never asks for administrator rights. When Windows
  doesn't give a clear answer (device encryption, for example, is only reported to an administrator on some PCs), it
  says "Couldn't tell" instead of guessing, and shows the command to check it yourself.
- Secure Boot is a firmware setting that many developer PCs turn off on purpose (Linux, unsigned drivers), so it's
  shown as optional and doesn't count as a problem. Protections that are off count on the Security tab and appear on
  Home under "Needs your attention".
- `devsweep security` prints the protections before the secrets, and `devsweep security --json` adds `protections`
  next to `findings`. `devsweep ports --json` no longer includes full command lines, which can hold passwords.

## "Always ignore" is easy to undo (P25)

- **Undo.** Right after you choose Always ignore (from an item's right-click menu or its details), Clean up shows "<item> will be
  left out of every scan." with an **Undo** button. Undo puts the item back exactly where it was.
- **Ignored, under Clean up in the sidebar.** It shows how many items are ignored, even before your first scan. The page lists
  them by name, with where each one is, and a **Stop ignoring** button for each. Clean up also has a small "N ignored" link that
  opens it.
- **Bringing an item back shows it at once.** If the last scan found it, it's back in Clean up right away, without scanning
  again. If the last scan didn't have it, DevSweep says it will show after the next scan.
- Settings, Ignored items still lists the same items, and stopping there brings them back at once too.

## Ask your coding agent, and devsweep on PATH (P24)

- **Settings, AI coding agents** adds a DevSweep skill to Claude Code or Codex. Ask "what's filling up my disk?" and
  the agent runs DevSweep's read-only checks (scan, security, ports, tools, projects) and explains the answer. The
  skill tells agents never to clean or delete anything: cleaning stays in the app, where you review it. Each agent's
  row says whether it's on this PC and whether the skill is added, with Add, Update (when an older version is there)
  and Remove. Remove deletes only the file DevSweep added, and a different skill called devsweep is left alone.
- **The `devsweep` command is on your PATH.** The installer adds DevSweep's `scripts` folder to your user PATH (no
  administrator rights) and the uninstaller takes it off; upgrading never adds it twice. Open a new terminal and try
  `devsweep scan`, `devsweep security` or `devsweep ports`. Settings shows whether it's on PATH. The portable zip
  leaves PATH alone, and Scoop already adds the command. The skill also names devsweep's full path, so agents can run
  it either way.
- `devsweep skill` prints the skill; `devsweep skill install`, `remove` and `status` do the same as Settings from the
  command line.
