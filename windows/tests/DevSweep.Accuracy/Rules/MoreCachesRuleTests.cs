using DevSweep.Accuracy.Projects;
using DevSweep.Core.Cleaning;
using DevSweep.Core.Rules;
using DevSweep.Core.Scanning;
using DevSweep.Fixtures;
using Xunit;

namespace DevSweep.Accuracy.Rules;

/// <summary>
/// P14 (Mac 56c0bae) on a fixture machine on real NTFS: old AI agent builds, idle Android emulators, old dev tool
/// logs, build folders git tracks or CACHEDIR.TAG marks, folders DevSweep never scans and the open-files check.
/// </summary>
public sealed class MoreCachesRuleTests(ITestOutputHelper output) : IDisposable
{
    private const long Mb = 1024 * 1024;
    private readonly MachineFixture _machine = PackPathRuleTests.Windows(new MachineFixture("more-caches"));

    public void Dispose() => _machine.Dispose();

    private string ClaudeVersions => Path.Join(_machine.Profile, ".local", "share", "claude", "versions");

    [Fact]
    public async Task Old_claude_code_builds_are_offered_but_the_one_the_command_is_kept()
    {
        foreach (string version in (string[])["2.0.10", "2.0.14", "2.0.19", "2.0.22"])
        {
            MachineFixture.Allocate(Path.Join(ClaudeVersions, version), 60 * Mb);
        }

        string command = Path.Join(_machine.Profile, ".local", "bin", "claude.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(command)!);
        Ntfs.CreateHardLink(command, Path.Join(ClaudeVersions, "2.0.19"));

        Finding finding = Only(await _machine.ScanAsync([Category.Toolchains]), "claude-code-old-versions");

        Assert.Equal([Path.Join(ClaudeVersions, "2.0.10"), Path.Join(ClaudeVersions, "2.0.14")], finding.Paths.Order(StringComparer.Ordinal));
        Assert.Equal(Risk.OldVersion, finding.Risk);
        Assert.Equal([CleanActionKind.Trash], finding.Actions.Select(a => a.Kind));
        Assert.Equal("2.0.19", finding.Facts["active"]);
        Assert.Contains(finding.Checks, c => c.Text.Contains("uses 2.0.19 (the command is the same file)", StringComparison.Ordinal));
        Assert.Contains(finding.Checks, c => c.Text.Contains("2.0.22 also stays", StringComparison.Ordinal));
        PackPathRuleTests.AssertExact(finding, 120 * Mb, output);
    }

    [Fact]
    public async Task A_copied_command_finds_its_build_and_a_running_build_stays()
    {
        MachineFixture.Write(Path.Join(ClaudeVersions, "2.0.19"), new string('a', 4000));
        MachineFixture.Write(Path.Join(ClaudeVersions, "2.0.22"), new string('b', 4000));
        MachineFixture.Allocate(Path.Join(ClaudeVersions, "2.0.10"), 60 * Mb);
        MachineFixture.Allocate(Path.Join(ClaudeVersions, "2.0.14"), 60 * Mb);

        string command = Path.Join(_machine.Profile, ".local", "bin", "claude.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(command)!);
        File.Copy(Path.Join(ClaudeVersions, "2.0.22"), command);
        _machine.Programs.Add(Path.Join(ClaudeVersions, "2.0.10"));

        Finding finding = Only(await _machine.ScanAsync([Category.Toolchains]), "claude-code-old-versions");

        Assert.Equal([Path.Join(ClaudeVersions, "2.0.14")], finding.Paths);
        Assert.Contains(finding.Checks, c => c.Text.Contains("uses 2.0.22 (the command is a copy of it)", StringComparison.Ordinal));
        Assert.Contains(finding.Checks, c => c.Text.Contains("2.0.10 still running", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_launcher_script_names_the_cursor_agent_build_in_use()
    {
        string versions = Path.Join(_machine.Local, "cursor-agent", "versions");
        foreach (string version in (string[])["2025.09.12-aa11", "2025.10.01-bb22", "2025.10.20-cc33"])
        {
            MachineFixture.Allocate(Path.Join(versions, version, "cursor-agent.exe"), 60 * Mb);
        }

        MachineFixture.Write(Path.Join(_machine.Local, "cursor-agent", "cursor-agent.cmd"),
            "@echo off\r\n\"%LOCALAPPDATA%\\cursor-agent\\versions\\2025.10.01-bb22\\cursor-agent.exe\" %*\r\n");

        Finding finding = Only(await _machine.ScanAsync([Category.Toolchains]), "cursor-agent-old-versions");

        Assert.Equal([Path.Join(versions, "2025.09.12-aa11")], finding.Paths);
        Assert.Contains(finding.Checks, c => c.Text.Contains("the launcher names it", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Nothing_is_offered_when_the_build_in_use_cant_be_told()
    {
        string versions = Path.Join(_machine.Profile, ".copilot", "pkg", "win32-x64");
        foreach (string version in (string[])["0.0.320", "0.0.330", "0.0.340"])
        {
            MachineFixture.Allocate(Path.Join(versions, version, "copilot.exe"), 60 * Mb);
        }

        MachineFixture.Write(Path.Join(_machine.Profile, ".local", "bin", "copilot.exe"), "a different program");
        MachineFixture.Allocate(Path.Join(ClaudeVersions, "2.0.10"), 60 * Mb);
        MachineFixture.Allocate(Path.Join(ClaudeVersions, "2.0.14"), 60 * Mb);
        MachineFixture.Allocate(Path.Join(ClaudeVersions, "2.0.19"), 60 * Mb);

        ScanResult result = await _machine.ScanAsync([Category.Toolchains]);

        Assert.DoesNotContain(result.Findings, f => f.RuleId is "copilot-cli-old-versions" or "claude-code-old-versions");
        Assert.Contains(result.Report.Checks.Single(c => c.Id == "copilot-cli-old-versions").Notes, n => n.Contains("can't be told", StringComparison.Ordinal));
        Assert.Contains(result.Report.Checks.Single(c => c.Id == "claude-code-old-versions").Notes, n => n.Contains("isn't there", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Idle_emulators_go_with_their_ini_but_recent_and_running_ones_stay()
    {
        string avd = Path.Join(_machine.Profile, ".android", "avd");
        string old = Emulator(avd, "Pixel_6_API_31", "Pixel 6 API 31", 31, DateTime.UtcNow.AddDays(-150));
        Emulator(avd, "Pixel_8_API_35", "Pixel 8 API 35", 35, DateTime.UtcNow.AddDays(-3));
        string running = Emulator(avd, "Tablet_API_33", "Tablet API 33", 33, DateTime.UtcNow.AddDays(-150));
        MachineFixture.Write(Path.Join(running, "hardware-qemu.ini.lock"), "1234");
        MachineFixture.Age(running, DateTime.UtcNow.AddDays(-150));

        ScanResult result = await _machine.ScanAsync([Category.Android]);

        Finding finding = Only(result, "android-emulators");
        Assert.Equal("Android emulator Pixel 6 API 31", finding.Title);
        Assert.Equal([old, Path.Join(avd, "Pixel_6_API_31.ini")], finding.Paths);
        Assert.Equal(Risk.HoldsData, finding.Risk);
        Assert.Equal([CleanActionKind.Trash], finding.Actions.Select(a => a.Kind));
        Assert.StartsWith("Last used ", finding.Subtitle, StringComparison.Ordinal);
        Assert.Contains(finding.Checks, c => c.Text.Contains("API 31", StringComparison.Ordinal));
        Assert.Contains(result.Report.Checks.Single(c => c.Id == "android-emulators").Notes, n => n.Contains("lock files", StringComparison.Ordinal));
        Assert.Contains("emulator", finding.Blockers);
    }

    [Fact]
    public async Task Dev_tool_logs_only_after_thirty_days()
    {
        string logs = Path.Join(_machine.Local, "JetBrains", "Rider2024.3", "log");
        string old = MachineFixture.Allocate(Path.Join(logs, "idea.log.3"), 60 * Mb);
        MachineFixture.Age(old, DateTime.UtcNow.AddDays(-45));
        MachineFixture.Allocate(Path.Join(logs, "idea.log"), 60 * Mb);

        Finding finding = Only(await _machine.ScanAsync([Category.Leftovers]), "dev-tool-logs");

        Assert.Equal([old], finding.Paths);
        PackPathRuleTests.AssertExact(finding, 60 * Mb, output);
    }

    [Fact]
    public async Task Codex_staging_folders_only_after_a_week()
    {
        string tmp = Path.Join(_machine.Profile, ".codex", ".tmp", "bundled-marketplaces");
        string old = Path.Join(tmp, "openai-bundled.staging-1a2b");
        MachineFixture.Allocate(Path.Join(old, "plugin.bin"), 20 * Mb);
        MachineFixture.Age(old, DateTime.UtcNow.AddDays(-10));
        MachineFixture.Allocate(Path.Join(tmp, "openai-bundled.staging-3c4d", "plugin.bin"), 20 * Mb);

        Finding finding = Only(await _machine.ScanAsync([Category.Leftovers]), "codex-staging");

        Assert.Equal([old], finding.Paths);
    }

    [Fact]
    public async Task Build_folders_git_tracks_are_never_listed_and_tagged_or_swift_ones_are()
    {
        if (GitFixture.SkipReason is { } reason)
        {
            Assert.Skip(reason);
        }

        string src = Path.Join(_machine.Root, "src");
        DateTime old = DateTime.UtcNow.AddDays(-60);

        string trackedApp = Path.Join(src, "tracked-app");
        MachineFixture.Write(Path.Join(trackedApp, "vite.config.js"), "export default {}");
        MachineFixture.Write(Path.Join(trackedApp, "dist", "CACHEDIR.TAG"), ArtifactSignature());
        MachineFixture.Write(Path.Join(trackedApp, "dist", "index.html"), "<html></html>");
        MachineFixture.Allocate(Path.Join(trackedApp, "dist", "assets", "app.js"), 60 * Mb);
        GitFixture.Git(trackedApp, "init");
        GitFixture.Git(trackedApp, "add", "vite.config.js", "dist/index.html");
        GitFixture.Git(trackedApp, "commit", "-m", "site");
        MachineFixture.Age(trackedApp, old);

        string tagged = Path.Join(src, "tagged-tool");
        MachineFixture.Write(Path.Join(tagged, "Makefile"), "all:");
        MachineFixture.Write(Path.Join(tagged, "build", "CACHEDIR.TAG"), ArtifactSignature());
        MachineFixture.Allocate(Path.Join(tagged, "build", "out.o"), 60 * Mb);
        MachineFixture.Age(tagged, old);

        string untagged = Path.Join(src, "untagged-tool");
        MachineFixture.Write(Path.Join(untagged, "Makefile"), "all:");
        MachineFixture.Allocate(Path.Join(untagged, "build", "release.zip"), 60 * Mb);
        MachineFixture.Age(untagged, old);

        string swift = Path.Join(src, "swift-pkg");
        MachineFixture.Write(Path.Join(swift, "Package.swift"), "// swift-tools-version:5.9");
        MachineFixture.Allocate(Path.Join(swift, ".build", "debug", "app.exe"), 60 * Mb);
        MachineFixture.Age(swift, old);

        ScanResult result = await _machine.ScanAsync([Category.Projects], projectRoots: [src]);
        foreach (Finding f in result.Findings)
        {
            output.WriteLine($"{f.Title}: {string.Join(" | ", f.Checks.Select(c => c.Text))}");
        }

        Assert.Equal([".build in swift-pkg", "build in tagged-tool"], result.Findings.Select(f => f.Title).Order(StringComparer.Ordinal));
        Assert.Contains(result.Findings.Single(f => f.Title == "build in tagged-tool").Checks, c => c.Text.Contains("CACHEDIR.TAG", StringComparison.Ordinal));
        Assert.Contains(result.Report.Checks.Single(c => c.Id == "stale-project-artifacts").Notes, n => n.Contains("git tracks 1 file", StringComparison.Ordinal));
        Assert.True(Directory.Exists(Path.Join(trackedApp, "dist")));
    }

    [Fact]
    public async Task Folders_DevSweep_never_scans_are_left_out_of_rules_and_projects()
    {
        MachineFixture.Allocate(Path.Join(_machine.Local, "pnpm", "store", "v10", "files", "00", "abc"), 210 * Mb);
        string src = Path.Join(_machine.Root, "src");
        string client = Path.Join(src, "client-work");
        MachineFixture.Write(Path.Join(client, "web", "package.json"), "{}");
        MachineFixture.Allocate(Path.Join(client, "web", "node_modules", "pkg", "a.bin"), 60 * Mb);
        MachineFixture.Age(client, DateTime.UtcNow.AddDays(-60));

        ScanResult before = await _machine.ScanAsync([Category.PackageCaches, Category.Projects], projectRoots: [src]);
        _machine.Excluded.Add(Path.Join(_machine.Local, "pnpm") + "\\");
        _machine.Excluded.Add(client);
        ScanResult after = await _machine.ScanAsync([Category.PackageCaches, Category.Projects], projectRoots: [src]);

        Assert.Contains(before.Findings, f => f.RuleId == "pnpm-store");
        Assert.Contains(before.Findings, f => f.RuleId == "stale-project-artifacts");
        Assert.DoesNotContain(after.Findings, f => f.RuleId is "pnpm-store" or "stale-project-artifacts");
        Assert.DoesNotContain(after.Findings.SelectMany(f => f.Paths), p => p.StartsWith(client, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task A_folder_a_program_has_files_open_in_is_left_out_with_its_name()
    {
        string classic = Path.Join(_machine.Local, "Yarn", "Cache");
        string berry = Path.Join(_machine.Local, "Yarn", "Berry", "cache");
        MachineFixture.Allocate(Path.Join(classic, "v6", "npm-a"), 60 * Mb);
        string held = MachineFixture.Allocate(Path.Join(berry, "b.zip"), 60 * Mb);
        _machine.OpenFiles = RestartManagerOpenFiles.Instance;
        using FileHolder holder = FileHolder.Start(held);

        ScanResult result = await _machine.ScanAsync([Category.PackageCaches]);

        Finding finding = Only(result, "yarn-cache");
        OpenFilesSummary summary = result.Report.OpenFiles!;
        output.WriteLine($"open files: asked {summary.Asked}, answered {summary.Answered}, left out {summary.LeftOut}, {string.Join(", ", summary.Programs)} in {summary.Seconds:0.00} s ({Elevation.Describe()})");
        if (summary.Answered == 0)
        {
            // Restart Manager can't name the holder for every account (a standard user gets "access denied" from
            // RmGetList): nothing is left out then, and the cleaner checks each item again before removing it.
            Assert.Equal(2, finding.Paths.Count);
            Assert.Equal(0, summary.LeftOut);
            return;
        }

        Assert.Equal([classic], finding.Paths);
        Assert.Contains(finding.Checks, c => c.Status == CheckStatus.Warning && c.Text.StartsWith("Left out " + berry, StringComparison.Ordinal)
            && c.Text.Contains("powershell", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(1, result.Report.OpenFiles!.LeftOut);

        holder.Dispose();
        ScanResult free = await _machine.ScanAsync([Category.PackageCaches]);
        Assert.Equal(2, Only(free, "yarn-cache").Paths.Count);
        Assert.Equal(0, free.Report.OpenFiles!.LeftOut);
    }

    private static string ArtifactSignature() => Core.Detectors.Projects.ArtifactKinds.CacheDirSignature + "\n# made by the build\n";

    private static string Emulator(string avd, string name, string display, int api, DateTime when)
    {
        string folder = Path.Join(avd, name + ".avd");
        MachineFixture.Write(Path.Join(folder, "config.ini"), $"avd.ini.displayname={display}\nimage.sysdir.1=system-images\\android-{api}\\google_apis\\x86_64\\\n");
        MachineFixture.Allocate(Path.Join(folder, "userdata-qemu.img"), 110 * Mb);
        MachineFixture.Write(Path.Join(avd, name + ".ini"), $"avd.ini.encoding=UTF-8\npath={folder}\ntarget=android-{api}\n");
        MachineFixture.Age(folder, when);
        return folder;
    }

    private Finding Only(ScanResult result, string ruleId)
    {
        foreach (Finding f in result.Findings.Where(f => f.RuleId == ruleId))
        {
            output.WriteLine($"{f.Title} ({f.Subtitle}): {string.Join(", ", f.Paths)}");
            foreach (Check check in f.Checks)
            {
                output.WriteLine($"  [{check.Status}] {check.Text}");
            }
        }

        foreach (string note in result.Report.Checks.FirstOrDefault(c => c.Id == ruleId)?.Notes ?? [])
        {
            output.WriteLine($"  note: {note}");
        }

        return Assert.Single(result.Findings, f => f.RuleId == ruleId);
    }
}
