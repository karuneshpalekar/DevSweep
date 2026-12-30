# Plan: Windows matches Mac 0.12.0 and 0.12.1 (Windows 0.4.0)

Status: **approved, runs unattended from 1:00 AM IST on 23 Dec 2026** (the person gave every permission: build each
phase, open a pull request per phase, merge it when CI is green, no questions). Windows keeps its own version line.

## Diff (Mac `main` 6a2d726..93733d6 vs `windows/` at 0.3.1)

| Mac commit | Mac change | Windows today | Phase |
|---|---|---|---|
| 78b7f79 (0.12.0) | **Is this Mac protected?** Health, Security: FileVault, firewall, Gatekeeper, SIP; why each matters, how to turn it on; read-only, never asks for a password; unclear answer said as such; firewall optional | Security lists secrets in files only | **P23** |
| 78b7f79 | **Agent skill:** Settings, AI coding agents adds a DevSweep skill (SKILL.md) to Claude Code or Codex; the agent runs read-only `devsweep` commands; cleaning stays in the app | none | **P24** |
| 78b7f79 | **`devsweep` comes with the app** (on PATH); `security` and `ports` print JSON | CLI zip and Scoop only; the installer doesn't put it on PATH | **P24** |
| 78b7f79 | **Undo for "Always ignore"** right after ignoring; Clean up has an "ignored" link listing ignored items by name; bringing one back shows it without a new scan | Ignore exists; un-ignore only in Settings | **P25** |
| cdd8f90 (0.12.1) | **Ignored in the sidebar** under Clean up, with Stop ignoring, there before a scan | Settings only | **P25** |
| cdd8f90 | Beta label at the bottom of the sidebar | done in 0.3.1 | – |
| ca54e31 | Removes the retired Swift Windows port | nothing under `windows/` | – |

## Phases (each: branch `windows-p2N-…` off `main`, plan first, CI green with screenshots looked at, PR, merge)

- **P23 Is this PC protected?** Health, Security gets a "Is this PC protected?" group, read-only, no admin prompt:
  BitLocker / Device encryption on the system drive, Windows Firewall (per profile), Microsoft Defender real-time
  protection (or the registered third-party antivirus via Security Center), Secure Boot, User Account Control,
  SmartScreen for apps, and Windows Update recency. Each: state, why it matters, how to turn it on (opens the right
  Settings page with `ms-settings:` links), "Couldn't tell" when Windows doesn't answer (never a guess). Optional items
  don't count as problems. `devsweep security` prints them and `--json` covers both secrets and protections; `ports`
  gets `--json` if missing. Tests on fake probes; sample data and tour shots in light/dark/hc.
- **P24 Agent skill and devsweep on PATH** (the skill was removed again in P29; PATH stays)**.** A Windows SKILL.md (read-only commands: scan, security, ports, runtimes,
  projects list; never clean/remove; points the person to the app). Settings, "AI coding agents": install/remove the
  skill for Claude Code (`%USERPROFILE%\.claude\skills\devsweep\SKILL.md`) and Codex (Codex's skills folder, as the Mac
  uses), showing which are installed. The installer adds the folder holding `devsweep.exe` to the user PATH (removed on
  uninstall), and the app ships `devsweep.exe`; winget manifest gains the command alias if the schema allows. Tests;
  installer job checks PATH add/remove.
- **P25 Ignored, easy to undo.** Undo right after "Always ignore" (in the inspector and Review), an "Ignored" sub-row
  under Clean up in the sidebar (count; works before a scan) with a list by name and Stop ignoring per item; bringing an
  item back shows it at once from the last scan without rescanning. Tests and tour shots.
- **Release prep (0.4.0)**: version, `windows/docs/release-notes/0.4.0.md` (beta), PR, merge, then a release
  candidate build (no publish). Publishing stays the person's call after the walk-through.

Order: P23 ∥ P25 (separate areas) → P24 (touches Settings and the installer) → 0.4.0 release candidate.
