# P23 plan: Is this PC protected?

Status: plan (2026-12-22). Phase P23 of the [Mac 0.12 parity plan](mac-0.12-parity-plan.md), the Windows
counterpart of the Mac's "Is this Mac protected?" (Mac commit 78b7f79, 0.12.0).

## What the Mac does

Health, Security gets a "This Mac" section above the secrets: FileVault, firewall, Gatekeeper and System
Integrity Protection. Each row shows a status tag (On, Off, "Off, optional", "Couldn't check"); its panel says
what it does, why it matters, what to do (only when off), the command to check it yourself, and an "Open System
Settings" button. Everything is read-only and nothing asks for a password. An answer macOS doesn't give clearly is
"couldn't check", never a guess. The firewall is off on every new Mac, so when off it is "optional" and never counted
as a problem. `devsweep security` prints the checks and `--json` prints `{ mac, secrets }`; `ports --json` leaves
out command lines (they can hold passwords).

## Windows checks

Each check is On, Off or "Couldn't tell". The readings come in one `ProtectionReadings` record (registry values
read directly, plus one PowerShell call with a 15-second limit for what only COM/CIM answers), and
`PcProtections.Evaluate` turns readings into checks, so tests feed readings for every state without touching
the machine. No reflection-based WMI (`System.Management` is not AOT-safe), no administrator rights, nothing is
written.

| Mac check | Windows check | How it is read (no administrator rights) | Off means | Required / optional | Opens |
|---|---|---|---|---|---|
| FileVault | **Device encryption / BitLocker** on the system drive | Shell property `System.Volume.BitLockerProtection` of `%SystemDrive%` (what Explorer's lock icon uses; readable by a standard user). `Win32_EncryptableVolume` and `manage-bde` need administrator rights, so they are only named as "check it yourself". 1, 6 on; 3 encrypting (on, being finished); 2 off; 4 decrypting, 5 suspended, 8 waiting for activation are off with the reason; anything else or no answer is "couldn't tell" | not encrypted, suspended, or the key isn't protected yet | required | `ms-settings:deviceencryption` |
| Firewall | **Windows Firewall** per profile | `EnableFirewall` per profile from the firewall's registry policy (Group Policy first, as P2's port verdicts already read), and the connected networks' categories from `Get-NetConnectionProfile` | off for a profile this PC is connected on. Off only for a profile it isn't on now is a note, not a problem. When which network is in use can't be told and a profile is off, it is "couldn't tell" | required (Windows ships with it on, unlike macOS) | `windowsdefender://network/` |
| Gatekeeper | **Virus protection** | Security Center: `root/SecurityCenter2` `AntiVirusProduct` (name and `productState`; bit 12 is real-time protection on, bit 4 definitions out of date) via `Get-CimInstance` in the PowerShell call. Any product on is On, named ("Microsoft Defender Antivirus", or the third-party one). Products listed but none on is Off. No Security Center (Windows Server) or no answer: couldn't tell | no antivirus is protecting in real time | required | `windowsdefender://threat/` |
| SIP | **Secure Boot** | `HKLM\SYSTEM\CurrentControlSet\Control\SecureBoot\State\UEFISecureBootEnabled` (1 on, 0 off); missing key: couldn't tell (the PC may start in legacy BIOS mode; `Confirm-SecureBootUEFI` needs administrator rights) | the firmware doesn't check what starts before Windows | **optional**: like the Mac's firewall it is a firmware setting, off on many developer PCs on purpose (Linux dual boot, unsigned drivers), and turning it on can stop such a PC from starting. Shown as "Off, optional", never counted | `ms-settings:recovery` (Advanced startup, UEFI firmware settings) |
| (Gatekeeper's "who made it") | **User Account Control** | `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System`: `EnableLUA` 0 is off; `ConsentPromptBehaviorAdmin` 0 ("never notify": programs get administrator rights without asking) is off; values not set are Windows' default (on); key missing: couldn't tell | programs can get administrator rights without asking | required | `UserAccountControlSettings.exe` (Windows' own UAC slider; it asks for consent itself when saving) |
| Gatekeeper | **SmartScreen for apps and files** | Group Policy `HKLM\SOFTWARE\Policies\Microsoft\Windows\System\EnableSmartScreen` (0 off, 1 on) first, then `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\SmartScreenEnabled` ("Off" off; "Warn", "Prompt", "RequireAdmin", "On" on). Not set at all: Windows' documented default (on). Any other value: couldn't tell | downloaded apps open without a reputation check | required | `windowsdefender://appbrowser/` |
| (none) | **Windows Update** | `Microsoft.Update.AutoUpdate` COM object's `Results.LastInstallationSuccessDate` (no rights needed), else the newest `Get-HotFix` install date | the last update installed over 60 days ago (monthly security updates means two have been missed) | required | `ms-settings:windowsupdate` |

Wording per check: a one-line summary of what it does, "Why it matters", "What to do" (only when off; "Nothing to
do." when on; when couldn't tell: "Windows didn't give a clear answer, so DevSweep won't guess. Run the command
below to see what it says."), "Check it yourself" with the PowerShell command (marked when it needs an administrator
terminal), and "DevSweep only reads this setting. It never changes it." The button says "Open Windows Security" or
"Open Settings" and is shown only when the check isn't on; it opens only a link from a fixed list
(`ms-settings:`, `windowsdefender:`, `UserAccountControlSettings.exe`).

## Where it shows

- **Health, Security**: a "This PC" group ("Is this PC protected?") above the secrets, one row per check with
  an icon, title, summary, status tag (green On, amber Off, neutral "Off, optional" and "Couldn't tell") and an info
  button; the side panel as above. The empty "No secrets lying around" card becomes a line in a Secrets section when
  protections are shown, like the Mac.
- **Counts**: the Security tab number and Home's "needs your attention" include protections that need attention
  (off and required). The sidebar's Health number is left to P25's sidebar work (another branch edits the sidebar);
  noted as a follow-up.
- **Speed**: the protection reading runs in parallel with the file scan inside Health's Security check; the
  PowerShell call has a 15-second limit and anything it doesn't answer is "couldn't tell".
- **CLI**: `devsweep security` prints the protections first (`✓`/`!`/`?`, title, status, what to do when not on).
  `--json` adds `protections` next to the existing `findings` (the secrets). `ports --json` already exists; like
  the Mac it now leaves out command lines. JSON is serialised by a Core context (`HealthJson`) so tests check the shapes.
- **No "Don't remind me"** in this phase: it is ignore code, which P25 changes on another branch. Optional checks
  never count, so nothing nags.

## Tests

- Evaluate on fake readings: each check On, Off and couldn't tell (including BitLocker suspended/waiting for
  activation, firewall off only on an inactive profile, network unknown, AV listed but off, third-party AV,
  definitions out of date, Secure Boot missing key, UAC never notify, SmartScreen policy over local value and
  unknown value, Windows Update 10 and 90 days and no date). Optional Secure Boot never needs attention.
- PowerShell output parser (lines `key=value`), the settings-link allowlist.
- JSON shapes: `security --json` has `findings` and `protections` (kind, state, status, optional, needsAttention);
  `ports --json` has no `commandLine`.
- View model: protections in the Security count and Home attention; sample data with On, Off-optional and
  couldn't-tell rows (counts elsewhere unchanged).
- Tour: `health-security-protection` in light, dark and high contrast, and one protection panel in light/dark/hc.

## Status

Done; see [p23-pc-protection.md](p23-pc-protection.md).

- [x] Core: models, evaluation, Windows reader, `HealthJson`
- [x] CLI: security text and JSON, ports JSON without command lines
- [x] App: rows, panel, counts, Home attention, sample data, tour shots
- [x] Tests, release notes, parity checklist
- [x] CI green, screenshots looked at
