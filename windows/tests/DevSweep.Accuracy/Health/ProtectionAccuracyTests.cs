using System.Diagnostics;
using DevSweep.Core.Cleaning;
using DevSweep.Core.Health.Security;
using Xunit;

namespace DevSweep.Accuracy.Health;

/// <summary>
/// "Is this PC protected?" on the real machine, read-only: the PowerShell part runs to its end within its time limit
/// (as administrator and as a standard user), and the readings are printed so the runner's answers can be looked at.
/// Nothing is changed.
/// </summary>
public sealed class ProtectionAccuracyTests(ITestOutputHelper output)
{
    [Fact]
    public async Task The_PowerShell_part_runs_to_the_end_without_errors_in_time()
    {
        string powershell = Path.Join(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        CommandResult result = await CommandRunner.RunAsync([powershell, "-NoProfile", "-NonInteractive", "-NoLogo", "-Command", WindowsProtectionReader.Script], TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        output.WriteLine($"PowerShell took {result.Elapsed.TotalSeconds:0.0} s, exit {result.ExitCode}");
        output.WriteLine(result.StandardOutput);
        output.WriteLine(result.StandardError);
        Assert.False(result.TimedOut);
        Assert.Contains("done=1", result.StandardOutput, StringComparison.Ordinal);
        Assert.True(result.Elapsed < TimeSpan.FromSeconds(15), $"took {result.Elapsed}");
    }

    [Fact]
    public void The_readings_come_back_quickly_and_every_protection_has_an_answer_or_says_it_couldnt_tell()
    {
        var clock = Stopwatch.StartNew();
        ProtectionReadings readings = WindowsProtectionReader.Instance.Read();
        clock.Stop();
        IReadOnlyList<PcProtection> all = PcProtections.Evaluate(readings, DateTimeOffset.Now);
        output.WriteLine($"read in {clock.Elapsed.TotalSeconds:0.0} s");
        foreach (PcProtection p in all)
        {
            output.WriteLine($"{p.Title}: {p.Status}. {p.Detail}");
        }

        Assert.Equal(7, all.Count);
        Assert.True(readings.UacKeyFound, "the UAC policy key is on every Windows");
        Assert.NotNull(readings.Firewall);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20), $"took {clock.Elapsed}");
    }
}
