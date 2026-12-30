# DevSweep for Windows: next release (draft)

Draft notes for the next Windows release. Each milestone adds its own section; rename to `<version>.md` when releasing.

## AI coding agents is gone

- Settings no longer has the "AI coding agents" section, and the `devsweep skill` command is removed.
- The `devsweep` command itself stays on your PATH: `devsweep scan`, `security` and `ports` work as before.
- If you added the skill in 0.4.0 or 0.4.1, delete its folder yourself: `%USERPROFILE%\.claude\skills\devsweep` for Claude
  Code, `%USERPROFILE%\.agents\skills\devsweep` for Codex.
