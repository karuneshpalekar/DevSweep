using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace DevSweep;

/// <summary>
/// Talks to devsweep.exe, which ships with the app (in its cli folder). Every scan and every
/// change goes through it, so the Windows app and the command line behave the
/// same and share the same safety checks.
/// </summary>
public sealed class DevSweepCli
{
    public string ExecutablePath { get; }

    public DevSweepCli(string? executablePath = null)
    {
        // The app ships the command line in a cli folder, with its own runtime
        // DLLs: "devsweep.exe" next to "DevSweep.exe" would be the same name on Windows.
        ExecutablePath = executablePath ?? Path.Combine(AppContext.BaseDirectory, "cli", OperatingSystem.IsWindows() ? "devsweep.exe" : "devsweep");
    }

    public sealed class CliException(string message) : Exception(message);

    /// <summary>Runs devsweep with arguments, feeding <paramref name="input"/> to it.</summary>
    public async Task<string> RunAsync(IEnumerable<string> args, string? input = null, CancellationToken ct = default,
                                       IProgress<string>? progress = null)
    {
        var psi = new ProcessStartInfo(ExecutablePath)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = input != null,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi) ?? throw new CliException($"Couldn't start {ExecutablePath}.");
        var errors = new StringBuilder();
        p.ErrorDataReceived += (_, e) => { if (e.Data is { } line) { errors.AppendLine(line); progress?.Report(line); } };
        p.BeginErrorReadLine();
        if (input != null)
        {
            await p.StandardInput.WriteAsync(input.AsMemory(), ct);
            p.StandardInput.Close();
        }
        var output = await p.StandardOutput.ReadToEndAsync(ct);
        await p.WaitForExitAsync(ct);
        if (p.ExitCode != 0)
            throw new CliException(errors.Length > 0 ? errors.ToString().Trim() : output.Trim());
        return output;
    }

    public async Task<ScanResult> ScanAsync(CancellationToken ct = default) =>
        ParseScan(await RunAsync(new[] { "scan", "--json-full" }, ct: ct));

    /// <summary>Reads a scan, keeping each finding's own JSON for cleaning later.</summary>
    public static ScanResult ParseScan(string json)
    {
        var result = JsonSerializer.Deserialize<ScanResult>(json, JsonOptions.Read) ?? new ScanResult();
        using var doc = JsonDocument.Parse(json);
        var raws = doc.RootElement.GetProperty("findings").EnumerateArray().ToList();
        for (int i = 0; i < result.Findings.Count && i < raws.Count; i++)
            result.Findings[i].Raw = raws[i].Clone();
        return result;
    }

    public async Task<List<Outcome>> ApplyAsync(Plan plan, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        var output = await RunAsync(new[] { "apply-plan", "--confirm" }, plan.ToJson(), ct, progress);
        return JsonSerializer.Deserialize<List<Outcome>>(output, JsonOptions.Read) ?? new();
    }

    public async Task<List<HistoryEntry>> HistoryAsync(CancellationToken ct = default) =>
        JsonSerializer.Deserialize<List<HistoryEntry>>(await RunAsync(new[] { "history", "--json" }, ct: ct), JsonOptions.Read) ?? new();

    public Task RestoreAsync(string historyId, CancellationToken ct = default) => RunAsync(new[] { "restore", historyId }, ct: ct);

    public async Task<List<string>> ListAsync(string command, CancellationToken ct = default) =>
        JsonSerializer.Deserialize<List<string>>(await RunAsync(new[] { command, "--json" }, ct: ct), JsonOptions.Read) ?? new();

    public Task<List<string>> IgnoredAsync(CancellationToken ct = default) => ListAsync("ignored", ct);
    public Task<List<string>> ExcludedAsync(CancellationToken ct = default) => ListAsync("excluded", ct);
    public Task<List<string>> ProjectFoldersAsync(CancellationToken ct = default) => ListAsync("project-folders", ct);

    public Task IgnoreAsync(string findingId) => RunAsync(new[] { "ignore", findingId });
    public Task UnignoreAsync(string findingId) => RunAsync(new[] { "unignore", findingId });
    public Task ExcludeAsync(string folder) => RunAsync(new[] { "exclude", folder });
    public Task IncludeAsync(string folder) => RunAsync(new[] { "include", folder });

    public Task SetProjectFoldersAsync(IEnumerable<string>? folders) => folders == null
        ? RunAsync(new[] { "project-folders", "--reset" })
        : RunAsync(new[] { "project-folders", "--set" }.Concat(folders));
}
