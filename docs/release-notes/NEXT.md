DevSweep NEXT finds more of what developer tools leave behind: caches from more languages and command-line tools, old builds of AI coding tools, developer app caches, Android emulators you no longer use and old logs. It also checks more carefully before it removes anything, and lets you keep it out of folders altogether.

Requires macOS 14 Sonoma or later.

## What changed

- **More tool caches.** Bun, pnpm, Corepack, Yarn, Deno, Turbo, Vite, Prisma, uv, Poetry, PDM, pipx, conda and mamba, Ruff, mypy, pre-commit, RubyGems and Bundler, Composer, NuGet, Dart and Flutter, Zig, Bazel, Terraform, kubectl, mise and asdf. Where a tool has its own clean command (`uv cache clean`, `pnpm store prune`, `conda clean`…), DevSweep runs that. Only the download cache is offered. Installed tools, Python versions, virtual environments and Poetry's environments are left alone.
- **Old AI tool builds.** Claude Code, cursor-agent and the GitHub Copilot CLI keep every update they download. DevSweep keeps the build the command uses plus one spare, and offers the rest. If it can't tell which build is in use, it offers nothing.
- **AI tool leftovers.** Codex's downloaded runtimes, unfinished plugin downloads and old crash reports. The caches of the browsers AI agents drive (Playwright MCP, Chrome DevTools MCP, Antigravity) are offered, but their sign-ins are kept. Puppeteer's downloaded Chrome builds are offered too. Your Codex, Gemini and Copilot settings, logins and sessions are never touched.
- **Developer app caches.** Postman, Insomnia, TablePlus, DBeaver, MongoDB Compass, Charles, Proxyman and GitHub Desktop. Only their cache folders, never saved connections, collections or sessions, and only while the app is installed.
- **Android emulators you haven't started in 60 days.** Each one is listed on its own with when you last used it. They go to the Trash, so you can restore one from History. The Android SDK's download cache is listed too.
- **Old logs.** Logs from the Claude app, the iOS Simulator and JetBrains IDEs, plus crash reports, once they're more than 30 days old.
- **Build output in idle projects.** Rust and Maven `target` and Swift `.build` folders. A `build` or `dist` folder is only listed when the tool that made it marked it as a cache.

## Safer cleaning

- **Folders DevSweep never scans.** A new list in Settings. Nothing inside these folders is listed, measured or cleaned, and Projects doesn't look in them either. The `devsweep` command line uses the same list.
- **Nothing in use.** Anything a running program has open is left out, and the item says which program has it open. DevSweep asks again right before it removes anything.
- **Never files in git.** A `build`, `dist`, `target`, `.build` or `node_modules` folder that has files tracked by git is never listed or removed.
- **Checked again just before removal.** Each item must still be there, must not lead outside your home folder through a link, and must not have grown far beyond what you reviewed. If it has, DevSweep asks you to scan again.
