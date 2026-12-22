# P23: Is this PC protected?

Status: built (2026-12-22) on `windows-p23-pc-protection`. Plan: [p23-pc-protection-plan.md](p23-pc-protection-plan.md).
The Windows counterpart of the Mac's "Is this Mac protected?" (0.12.0).

## What shipped

- **Health, Security** starts with an "Is this PC protected?" group: device encryption, Windows Firewall, virus
  protection, Secure Boot, User Account Control, SmartScreen for apps and files, Windows Update. Each row has a status
  tag (On / Off / "Off, optional" / "Couldn't tell"; Windows Update: Recent / Out of date) and an info button. The panel
  has What DevSweep found, Why it matters, What to do, Check it yourself (the PowerShell command, with a Copy button and a
  note when it answers only as administrator) and, when the protection isn't on, a pinned button that opens the right
  page of Settings or Windows Security. Only links on a fixed list are opened (`ms-settings:`, `windowsdefender://`,
  `UserAccountControlSettings.exe`). DevSweep never changes a setting and never asks for administrator rights.
- When there are no secrets but protections are shown, "No secrets lying around" becomes a line in a Secrets section,
  as on the Mac.
- Protections that are off and not optional count on the Security tab and in the sidebar's Health number, and are Home
  "needs your attention" rows that open their panel.
- After P25 merged: Health's Security lists and its "N ignored" line refresh as soon as an item is brought back
  elsewhere (Clean up, Ignored, or Settings), not only after the next check.
- `devsweep security` prints the protections first (`+` on, `!` off, `?` couldn't tell; what to do when not on).
  `--json` has `protections` next to `findings`. `devsweep ports --json` (already there) now leaves out `commandLine`,
  as the Mac does. The Health commands' JSON moved to Core (`HealthJson`, `HealthCommandJsonContext`) so tests check it.

## What each check reads (no administrator rights)

| Check | Reads | Required / optional |
|---|---|---|
| Device encryption | Shell property `System.Volume.BitLockerProtection` of `%SystemDrive%` (PowerShell, `Shell.Application`); a standard user is told 0 where only an administrator may read it, which is "Couldn't tell without administrator rights" | required |
| Windows Firewall | `EnableFirewall` per profile in the registry (Group Policy first); connected networks' categories from `Get-NetConnectionProfile`. Off only for a profile this PC isn't on is a note | required |
| Virus protection | `root/SecurityCenter2` `AntiVirusProduct` (`productState` bit 12 real-time, bit 4 out-of-date definitions); when it lists none (Windows Server), Defender's own `Get-MpComputerStatus`; neither answering is "Couldn't tell", never "Off" | required |
| Secure Boot | `HKLM\SYSTEM\CurrentControlSet\Control\SecureBoot\State\UEFISecureBootEnabled` | **optional** (firmware setting, often off on purpose for Linux or unsigned drivers; like the Mac's firewall it never counts) |
| User Account Control | `EnableLUA`, `ConsentPromptBehaviorAdmin` (0 = never notify) | required |
| SmartScreen | Group Policy `EnableSmartScreen`, then `SmartScreenEnabled`; not set is Windows' documented default (on) | required |
| Windows Update | `Microsoft.Update.AutoUpdate` `Results.LastInstallationSuccessDate`, else the newest `Get-HotFix`; over 60 days is out of date | required |

Registry values are read directly; the rest comes from one Windows PowerShell call (15-second limit, numbers and ISO
dates only, each part in its own `try`) that runs while the folders are scanned, so Security takes no longer. No
`System.Management` (not usable from Native AOT). Anything not answered is "Couldn't tell", with the command to check
it yourself.

## Tests

- `PcProtectionTests` (Core, fake readings only): every check On, Off and couldn't tell; BitLocker states (suspended,
  waiting for activation, encrypting, unknown values); firewall off on the active / an inactive profile / not connected /
  network unknown; third-party and switched-off antivirus, out-of-date definitions; Secure Boot optional; UAC never
  notify; SmartScreen policy over the local value and unknown values; Windows Update at 60 and 90 days; the PowerShell
  output parser; the settings-link allowlist; `security --json` and `ports --json` shapes.
- `HealthViewModelTests`: protections on the Security tab, counted only when they need attention, the Home row opens
  the panel.
- `ProtectionAccuracyTests` (real runner, read-only, as administrator and as a standard user): the PowerShell part runs
  to its end in time; readings printed in the test log.
- Tour: `health-security-protection`, `health-security-protection-update` (Windows Update out of date, Open Settings)
  and `health-security-protection-unknown` (device encryption, couldn't tell) in light, dark and high contrast; checks
  that an Off protection counts, that a protection that's on offers no button, and that the buttons are reachable.

## On the CI runner (Windows Server, read by the accuracy test)

As administrator: device encryption Off (C: not encrypted), firewall On, Secure Boot Off (optional), UAC Off (never
notify, as the runner image is set up), SmartScreen On (default), Windows Update Recent (from `Get-HotFix`). As a
standard user the drive's state reads 0 and the update date isn't given, so both are "Couldn't tell". The first run
showed Security Center listing no antivirus on Server, which had read as "Off"; it now asks Defender itself and
otherwise says "Couldn't tell". The PowerShell part took 0.7 to 1.8 seconds.

## Not done / follow-ups

- No "Don't remind me" for a protection (the Mac has one): it is ignore code (P25's area). Optional checks never
  count, so nothing nags meanwhile.
- The CI workflow's smoke test of `devsweep security --json` doesn't print the protections (the workflow is outside
  `windows/`); the accuracy test prints the runner's readings instead. Readings on PCs with BitLocker, a third-party
  antivirus or Group Policy were not verified beyond the fake-reading tests.
