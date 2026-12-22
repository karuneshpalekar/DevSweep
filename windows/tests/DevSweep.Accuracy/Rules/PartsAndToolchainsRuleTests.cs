using System.Diagnostics;
using System.Text.RegularExpressions;
using DevSweep.Core.Cleaning;
using DevSweep.Core.Health.Runtimes;
using DevSweep.Core.Platform.Quarantine;
using DevSweep.Core.Platform.Recycling;
using DevSweep.Core.Rules;
using DevSweep.Core.Safety;
using DevSweep.Core.Scanning;
using Xunit;

namespace DevSweep.Accuracy.Rules;

/// <summary>
/// P16 on a fake profile on real NTFS: a browser's cache as one item with a part per profile, cleaned one profile at a time
/// through the same part choice <c>devsweep clean --part</c> makes; old Gradle daemon versions and old Kotlin/Native
/// toolchains with the newest kept; and the PostgreSQL upgrade's password line run by Windows PowerShell itself.
/// </summary>
public sealed partial class PartsAndToolchainsRuleTests(ITestOutputHelper output) : IDisposable
{
    private const long Mb = 1024 * 1024;
    private readonly MachineFixture _machine = PackPathRuleTests.Windows(new MachineFixture("parts-toolchains"));

    public void Dispose() => _machine.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string Chrome => Path.Join(_machine.Local, "Google", "Chrome", "User Data");

    [Fact]
    public async Task Choosing_one_browser_profile_cleans_only_its_cache_folders()
    {
        MachineFixture.Write(Path.Join(Chrome, "Local State"),
            """{"profile":{"last_used":"Default","info_cache":{"Default":{"name":"Alex"},"Profile 1":{"name":"Work","user_name":"alex@work.example"},"Profile 3":{"name":"Alex"}}}}""");
        string defaultCache = MachineFixture.Allocate(Path.Join(Chrome, "Default", "Cache", "Cache_Data", "data_1"), 30 * Mb);
        string workCache = MachineFixture.Allocate(Path.Join(Chrome, "Profile 1", "Cache", "Cache_Data", "data_1"), 25 * Mb);
        string workCode = MachineFixture.Allocate(Path.Join(Chrome, "Profile 1", "Code Cache", "js", "a"), 10 * Mb);
        string workGpu = MachineFixture.Allocate(Path.Join(Chrome, "Profile 1", "GPUCache", "data_0"), 5 * Mb);
        string workHistory = MachineFixture.Allocate(Path.Join(Chrome, "Profile 1", "History"), 1 * Mb);
        string thirdCache = MachineFixture.Allocate(Path.Join(Chrome, "Profile 3", "Cache", "Cache_Data", "data_1"), 20 * Mb);

        ScanResult result = await _machine.ScanAsync([Category.Browsers]);
        Finding chrome = Assert.Single(result.Findings, f => f.RuleId == "chrome-cache");
        foreach (string line in PartSelection.Lines(chrome))
        {
            output.WriteLine(line);
        }

        Assert.Equal(["Alex", "Work", "Alex"], chrome.Parts.Select(p => p.Title));
        Assert.Equal(["Default · the profile Chrome opens with", "alex@work.example", "Profile 3"], chrome.Parts.Select(p => p.Subtitle));
        Assert.Equal("3 profiles · choose which in Review", chrome.Subtitle);

        // devsweep clean chrome-cache --part Work
        PartChoice choice = PartSelection.Choose([chrome], ["work"], allParts: false);
        Assert.Empty(choice.Problems);
        FindingPart work = chrome.Parts[1];
        Assert.Equal([work.Path], choice.For(chrome));
        Assert.InRange(work.Size, 40 * Mb, (40 * Mb) + (256 * 1024));

        // Two profiles are called Alex: the name alone is refused, the path works.
        Assert.Single(PartSelection.Choose([chrome], ["Alex"], allParts: false).Problems);
        Assert.Equal([chrome.Parts[2].Path], PartSelection.Choose([chrome], [chrome.Parts[2].Path], allParts: false).For(chrome));

        // The fixture's Chrome isn't running; a real Chrome on the test machine must not stop the test.
        ActionOutcome done = await Cleaner().PerformAsync(new PlannedAction(chrome with { Blockers = [] }, new CleanAction(CleanActionKind.Delete), choice.For(chrome)), Ct);
        Assert.True(done.Succeeded, done.Message);
        Assert.False(File.Exists(workCache));
        Assert.False(File.Exists(workCode));
        Assert.False(File.Exists(workGpu));
        Assert.True(File.Exists(workHistory));
        Assert.True(File.Exists(defaultCache));
        Assert.True(File.Exists(thirdCache));
        Assert.True(File.Exists(Path.Join(Chrome, "Local State")));
    }

    [Fact]
    public async Task Old_gradle_daemon_versions_go_and_the_newest_stays()
    {
        string daemon = Path.Join(_machine.Profile, ".gradle", "daemon");
        MachineFixture.Allocate(Path.Join(daemon, "8.5", "daemon-1234.out.log"), 60 * Mb);
        MachineFixture.Allocate(Path.Join(daemon, "8.10.2", "daemon-2345.out.log"), 50 * Mb);
        MachineFixture.Allocate(Path.Join(daemon, "8.11-rc-1", "daemon-3456.out.log"), 5 * Mb);
        MachineFixture.Allocate(Path.Join(daemon, "8.12", "daemon-4567.out.log"), 70 * Mb);
        MachineFixture.Write(Path.Join(daemon, "8.12", "registry.bin"), "x");

        ScanResult result = await _machine.ScanAsync([Category.PackageCaches]);
        Finding finding = Assert.Single(result.Findings, f => f.RuleId == "gradle-daemons");

        Assert.Equal(
            new[] { Path.Join(daemon, "8.5"), Path.Join(daemon, "8.10.2"), Path.Join(daemon, "8.11-rc-1") }.Order(StringComparer.OrdinalIgnoreCase),
            finding.Paths.Order(StringComparer.OrdinalIgnoreCase));
        PackPathRuleTests.AssertExact(finding, 115 * Mb, output);
        Assert.Contains("8.12, the newest, stays", finding.Explanation!.Why, StringComparison.Ordinal);
        Assert.Equal([CleanActionKind.Delete], finding.Actions.Select(a => a.Kind));
        Assert.DoesNotContain(result.Findings, f => f.Paths.Any(p => p.StartsWith(Path.Join(daemon, "8.12"), StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public async Task Old_kotlin_native_toolchains_go_and_the_newest_stays()
    {
        string konan = Path.Join(_machine.Profile, ".konan");
        MachineFixture.Allocate(Path.Join(konan, "kotlin-native-prebuilt-windows-x86_64-1.9.24", "bin", "konanc.bat"), 120 * Mb);
        MachineFixture.Allocate(Path.Join(konan, "kotlin-native-prebuilt-windows-x86_64-2.0.21", "bin", "konanc.bat"), 110 * Mb);
        MachineFixture.Allocate(Path.Join(konan, "kotlin-native-prebuilt-windows-x86_64-2.1.0", "bin", "konanc.bat"), 100 * Mb);
        MachineFixture.Allocate(Path.Join(konan, "dependencies", "llvm", "a"), 150 * Mb);
        MachineFixture.Allocate(Path.Join(konan, "kotlin-native-prebuilt-linux-x86_64-1.9.0", "bin", "a"), 150 * Mb);

        ScanResult result = await _machine.ScanAsync([Category.Toolchains]);
        Finding finding = Assert.Single(result.Findings, f => f.RuleId == "kotlin-native-old");

        Assert.Equal(
            new[] { Path.Join(konan, "kotlin-native-prebuilt-windows-x86_64-1.9.24"), Path.Join(konan, "kotlin-native-prebuilt-windows-x86_64-2.0.21") }.Order(StringComparer.OrdinalIgnoreCase),
            finding.Paths.Order(StringComparer.OrdinalIgnoreCase));
        PackPathRuleTests.AssertExact(finding, 230 * Mb, output);
        Assert.Equal(Risk.OldVersion, finding.Risk);
        Assert.Equal([CleanActionKind.Trash], finding.Actions.Select(a => a.Kind));
        Assert.Contains("2.1.0 stays", finding.Explanation!.Why, StringComparison.Ordinal);
    }

    /// <summary>
    /// Windows PowerShell builds the statement psql reads from the password typed into the window: every character arrives as
    /// typed inside one SQL string literal, whatever it is.
    /// </summary>
    [Theory]
    [InlineData("plain")]
    [InlineData("with spaces and \"double quotes\"")]
    [InlineData("it's O'Brien's")]
    [InlineData("back\\slash $dollar `tick; semi | pipe")]
    public void The_postgres_password_statement_keeps_any_password_intact(string password)
    {
        string expression = AlterRole().Match(PostgresUpgrade.ChocolateySetPassword).Value;
        Assert.NotEmpty(expression);
        string script = "$Password = $env:DEVSWEEP_TEST_PASSWORD; [Console]::Out.Write(" + expression + ")";
        var start = new ProcessStartInfo("powershell.exe", ["-NoLogo", "-NoProfile", "-NonInteractive", "-Command", script])
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        start.Environment["DEVSWEEP_TEST_PASSWORD"] = password;
        using Process process = Process.Start(start)!;
        string stdout = process.StandardOutput.ReadToEnd();
        string stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();
        output.WriteLine(stdout);
        Assert.True(process.ExitCode == 0, stderr);
        Assert.Equal($"ALTER ROLE CURRENT_USER PASSWORD '{password.Replace("'", "''", StringComparison.Ordinal)}';", stdout);
    }

    /// <summary>The PowerShell string that builds the statement: <c>"ALTER ROLE ... ';"</c>.</summary>
    [GeneratedRegex("\"ALTER ROLE CURRENT_USER PASSWORD '\\$\\(.*?\\)';\"")]
    private static partial Regex AlterRole();

    private Cleaner Cleaner()
        => new(SafetyGuard.ForCurrentUser(), new HistoryStore(Path.Join(_machine.Root, "history.json")),
            new QuarantineStore(new FixedQuarantineLocations(Path.Join(_machine.Root, "quarantine"))), new RecycleBin(), new CleanerOptions { RecycleFileLimit = 0 });
}
