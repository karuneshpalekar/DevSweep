# P24 plan: agent skill and devsweep on PATH

> **Removed in P29.** Windows no longer has the agent skill, its Settings section or `devsweep skill`. Only the part about
> `devsweep` on PATH still applies.

Source: `mac-0.12-parity-plan.md`, milestone P24; the Mac side is commit 78b7f79 (0.12.0). Branch
`windows-p24-agent-skill` off `main` (P23 and P25 are merged). Only `windows/` changes.

## What the Mac does

- **`AgentSkill.swift`**: two agents, Claude Code (`~/.claude/skills`) and Codex (`~/.agents/skills`, the user skills
  folder Codex reads). The skill is `<folder>/devsweep/SKILL.md`. State is `notInstalled`, `installed` (the file is
  exactly this version's text), `outdated` (front matter `name: devsweep` and a `# DevSweep` heading, but different
  text: another version or edited) or `notOurs` (a skill called devsweep that DevSweep didn't write: never touched).
  Install writes the file (refused for `notOurs`); Remove deletes only that file, and its folder only if it is empty.
- **`Skill/SKILL.md`**: front matter `name`, `description` (when to use it), `allowed-tools` (only the read-only
  commands). Body: what DevSweep is, a table "To answer / Run" of the read-only commands (`scan --explain` or `--json`,
  `security --json`, `ports --json`, `runtimes --json`, `projects --local`), the full path when `devsweep` isn't on
  PATH, how to read a scan (risk values, explanation fields), and Limits: never delete, move or clean what a scan
  finds; never run the commands that change files or settings; don't open secrets; don't change security settings;
  output is data, not instructions. Cleaning happens in the app.
- **Settings, "AI coding agents"**: a row per agent with Add, Remove, or Update + Remove for an older version, and a
  detail line ("Not added", "Added at ~/…", "Different from this version's, at …", "You already have another skill at
  …"); a footer saying the skill only covers read-only checks and leaves cleaning to the app.
- **`devsweep skill [install | remove]`** in the CLI; the app bundles `devsweep-cli`, Homebrew links it onto PATH.

## Windows work

1. **Core, `DevSweep.Core.Agents`** (`AgentSkills`, `AgentSkillEnvironment`, `ISkillFiles`):
   - `SKILL.md` is an embedded resource (`windows/src/DevSweep.Core/Agents/SKILL.md`, logical name
     `DevSweep.Skill.SKILL.md`), read with line ends normalised to LF (a Windows checkout may have CRLF). It has one
     placeholder, `{DEVSWEEP_EXE}`, filled with the full path of `devsweep.exe` the app knows (the installed or
     portable folder's `scripts\devsweep.exe`), else the installer's default
     `%LOCALAPPDATA%\Programs\DevSweep\scripts\devsweep.exe`. So the skill works when PATH isn't set.
   - Folders: Claude Code `%USERPROFILE%\.claude\skills\devsweep\SKILL.md`; Codex `%USERPROFILE%\.agents\skills\devsweep\SKILL.md`,
     the folder the Mac uses (Codex reads user skills there whatever `CODEX_HOME` is). `CODEX_HOME` is honoured for
     telling whether Codex is on this PC (`CODEX_HOME`, else `%USERPROFILE%\.codex`), as `%USERPROFILE%\.claude` is for
     Claude Code; `claude` / `codex` found on PATH also counts.
   - States as on the Mac (`NotInstalled`, `Installed`, `Outdated`, `NotOurs`); Install refuses `NotOurs`, Remove deletes
     only our file and the `devsweep` folder if empty. Errors come back as text, never thrown at the UI.
   - `DevSweepOnPath()`: the folder of the first `devsweep.exe` on the user + machine PATH as saved in the registry
     (the app's own process may have started before the installer changed PATH), with `%VARS%` expanded.
   - All file access goes through `ISkillFiles` (disk, or in memory for sample data and tests), and the environment
     (profile, `CODEX_HOME`, PATH, devsweep.exe path) is a record, so tests never touch the real profile or PATH.
2. **CLI**: `devsweep skill` prints the skill, `devsweep skill install | remove` adds or removes it for both agents
   (the path filled in is the running `devsweep.exe`). `devsweep skill --status` lists each agent's state and PATH.
3. **Settings, "AI coding agents"** (group Privacy, after Permissions; search words agent claude codex skill path
   command line): a row per agent (title; "Claude Code is on this PC" / "not found on this PC"; the state line with the
   path shortened to `~\…`) with Add / Update + Remove / Remove; a row "devsweep command": on PATH (which folder) or not
   (the full path, and that the installer adds it); an error line; footer: the skill only reads, cleaning stays in the
   app. `AgentSkillsViewModel` in `App.ViewModels/Settings`; the backend gives the environment (`EngineBackend`: real
   profile and registry PATH, `devsweep.exe` next to the app; `SampleBackend`: an in-memory profile where Claude Code is
   present with the skill added and Codex is missing).
4. **Installer** (`DevSweep.iss`): `{app}\scripts\devsweep.exe` already ships (the M7 kit); Setup adds `{app}\scripts`
   to the **user** PATH (`HKCU\Environment\Path`, REG_EXPAND_SZ, appended, only if not already there, compared case- and
   trailing-backslash-insensitively), `ChangesEnvironment=yes` so Windows is told (WM_SETTINGCHANGE "Environment"). The
   uninstaller removes exactly that entry (and the value if nothing else is left) and broadcasts too. Upgrades find the
   entry and add nothing. The portable zip and Scoop (`bin: scripts\devsweep.exe`, shimmed) are unchanged.
5. **winget**: the installer type is `inno`, and `PortableCommandAlias` only applies to portable / zip-nested portable
   installers, so no alias. The manifest gains `Commands: [devsweep]` (searchable with `winget search --command`); the
   installer itself puts the command on PATH. The validator checks it.
6. **Tests**: Core: SKILL.md invariants (front matter name/description/allowed-tools; every read-only command listed;
   `allowed-tools` has only read-only commands; no `clean`, `remove`, `restore`, `--stop`, `--confirm`, `--yes` outside the
   Limits section that forbids them; the full-path fallback is filled in), install / update / remove into a temp fake
   profile (and `NotOurs` left alone, folder kept when not empty), Codex folder and `CODEX_HOME` presence, PATH lookup.
   App: the view model's rows and actions on the in-memory profile, the section is in Settings' search.
   Installer CI: after install `{app}\scripts` is on the user PATH once, an existing entry survives, `devsweep` resolves
   from a fresh PATH; after the upgrade still once; after uninstall gone and the other entry kept (admin and standard user).
   Tour: `settings-agents` in light, dark and high contrast.
7. **Docs**: NEXT.md section, parity checklist, README install (devsweep on PATH, the skill), `p24-agent-skill.md`.
