using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevSweep.App.ViewModels.Services;
using DevSweep.Core.Cleaning;
using DevSweep.Core.Health.Alerts;
using DevSweep.Core.Review;
using DevSweep.Core.Scanning;

namespace DevSweep.App.ViewModels;

/// <summary>
/// Runs scans: one status line (what is running), cancel, a calm hint when one check takes long, and the scan report afterwards.
/// Holds the current findings for every place. Like the Mac, there is no list of checks while scanning; each check's result is in
/// the scan report (Settings, Troubleshooting, Copy scan report).
/// </summary>
public sealed partial class ScanViewModel(IDevSweepBackend backend) : ObservableObject, IDisposable
{
    /// <summary>A check (or a measurement) running longer than this gets the slow-check hint (the Mac's ScanStallHint).</summary>
    public static readonly TimeSpan StallAfter = TimeSpan.FromSeconds(20);

    private readonly Dictionary<string, DateTimeOffset> _runningSince = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (Finding Finding, int Index)> _hidden = new(StringComparer.Ordinal);
    private ScanPhase? _phase;
    private CancellationTokenSource? _cancel;

    [ObservableProperty]
    public partial bool IsScanning { get; set; }

    [ObservableProperty]
    public partial string Status { get; set; } = "Not scanned yet";

    /// <summary>0 to 1.</summary>
    [ObservableProperty]
    public partial double Progress { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<Finding> Findings { get; set; } = [];

    [ObservableProperty]
    public partial ScanReport? Report { get; set; }

    [ObservableProperty]
    public partial ScanChanges? Changes { get; set; }

    [ObservableProperty]
    public partial DateTimeOffset? LastScan { get; set; }

    [ObservableProperty]
    public partial string? Error { get; set; }

    /// <summary>The check (or item being measured) that has been running longest, while scanning.</summary>
    [ObservableProperty]
    public partial string? OldestRunning { get; set; }

    /// <summary>When <see cref="OldestRunning"/> started, as far as the progress events tell.</summary>
    [ObservableProperty]
    public partial DateTimeOffset? OldestRunningSince { get; set; }

    /// <summary>"Still on Docker after 25 s. …" once one check has been running for <see cref="StallAfter"/>; null otherwise.</summary>
    [ObservableProperty]
    public partial string? StallHint { get; set; }

    /// <summary>The clock for the slow-check hint (tests and screenshots set a fixed one).</summary>
    public Func<DateTimeOffset> Clock { get; set; } = () => DateTimeOffset.UtcNow;

    public bool HasScanned => Report is not null;

    public long TotalBytes => Report?.TotalBytes ?? Findings.Sum(f => f.Size);

    /// <summary>Raised when a scan finished (not when it was cancelled).</summary>
    public event EventHandler? Finished;

    /// <summary>Raised whenever a scan result is put on screen (a finished scan, sample data, tests).</summary>
    public event EventHandler? Shown;

    partial void OnReportChanged(ScanReport? value) => OnPropertyChanged(nameof(HasScanned));

    partial void OnFindingsChanged(IReadOnlyList<Finding> value) => OnPropertyChanged(nameof(TotalBytes));

    partial void OnIsScanningChanged(bool value)
    {
        if (!value)
        {
            ClearRunning();
        }
    }

    /// <summary>The ids on the saved ignore list (Clean up sets this); a scan result never shows them.</summary>
    public Func<IReadOnlySet<string>>? IgnoredIds { get; set; }

    /// <summary>Shows a finished scan (sample data and tests use this too).</summary>
    public void Show(ScanResult result, ScanChanges? changes, DateTimeOffset when)
    {
        ArgumentNullException.ThrowIfNull(result);
        // Anything ignored while the scan ran stays out, and is remembered so it can come back without a scan (the Mac's hiddenFindings).
        IReadOnlySet<string> ignored = IgnoredIds?.Invoke() ?? new HashSet<string>();
        _hidden.Clear();
        var shown = new List<Finding>(result.Findings.Count);
        for (int i = 0; i < result.Findings.Count; i++)
        {
            Finding finding = result.Findings[i];
            if (ignored.Contains(finding.Id))
            {
                _hidden[finding.Id] = (finding, i);
            }
            else
            {
                shown.Add(finding);
            }
        }

        Findings = shown;
        Report = result.Report;
        Changes = changes;
        LastScan = when;
        Status = result.Report.Summary;
        Shown?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Drops findings that were cleaned (their ids).</summary>
    public void Remove(IReadOnlyCollection<string> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        Findings = [.. Findings.Where(f => !ids.Contains(f.Id))];
    }

    /// <summary>Takes a finding out of the list and remembers where it was, so <see cref="Unhide"/> can put it back without a scan.</summary>
    public Finding? Hide(string id)
    {
        int index = Findings.ToList().FindIndex(f => f.Id == id);
        if (index < 0)
        {
            return null;
        }

        Finding finding = Findings[index];
        _hidden[id] = (finding, index);
        Findings = [.. Findings.Where((_, i) => i != index)];
        return finding;
    }

    /// <summary>Puts a hidden finding back where it was; false when the last scan didn't have it.</summary>
    public bool Unhide(string id)
    {
        if (!_hidden.Remove(id, out (Finding Finding, int Index) hidden))
        {
            return false;
        }

        if (Findings.All(f => f.Id != id))
        {
            List<Finding> list = [.. Findings];
            list.Insert(Math.Min(hidden.Index, list.Count), hidden.Finding);
            Findings = list;
        }

        return true;
    }

    /// <summary>The finding the last scan had for an ignored id, if any.</summary>
    public Finding? Hidden(string id) => _hidden.TryGetValue(id, out (Finding Finding, int Index) hidden) ? hidden.Finding : null;

    [RelayCommand]
    public async Task ScanAsync()
    {
        if (IsScanning)
        {
            return;
        }

        _cancel = new CancellationTokenSource();
        ClearRunning();
        IsScanning = true;
        Error = null;
        Progress = 0;
        Status = "Starting…";
        try
        {
            var progress = new Progress<ScanProgress>(OnProgress);
            ScanResult result = await backend.ScanAsync(progress, _cancel.Token);
            long? free = backend.Volumes().FirstOrDefault(v => v.IsSystem)?.FreeBytes;
            ScanChanges? changes = backend.CompareAndRecord(result.Findings, free);
            Show(result, changes, backend.Now);
            Finished?.Invoke(this, EventArgs.Empty);
        }
        catch (OperationCanceledException)
        {
            Status = HasScanned ? "Scan stopped. The results below are from the previous scan." : "Scan stopped. Nothing was changed.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Error = ex.Message;
            Status = "The scan could not finish.";
        }
        finally
        {
            IsScanning = false;
            _cancel.Dispose();
            _cancel = null;
        }
    }

    [RelayCommand]
    public void Cancel() => _cancel?.Cancel();

    /// <summary>Applies one progress event (public so tests and screenshots can drive it).</summary>
    public void OnProgress(ScanProgress value)
    {
        ArgumentNullException.ThrowIfNull(value);
        Status = value.Text;
        Progress = value.Total == 0 ? 0 : (value.Phase == ScanPhase.Checking ? 0.7 : 0.3) * value.Done / value.Total
            + (value.Phase == ScanPhase.Measuring ? 0.7 : 0);
        Track(value);
    }

    /// <summary>Looks at the clock again for the slow-check hint (the page calls this every couple of seconds while scanning).</summary>
    public void Tick() => StallHint = Hint(OldestRunning, OldestRunningSince, Clock());

    /// <summary>The Mac's ScanStallHint text, or null while nothing has been running for <see cref="StallAfter"/>.</summary>
    public static string? Hint(string? check, DateTimeOffset? since, DateTimeOffset now)
    {
        if (check is null || since is not { } start || now - start < StallAfter)
        {
            return null;
        }

        return $"Still on {check} after {ScanReport.Duration((now - start).TotalSeconds)}. Big folders take a while to measure; anything still going after a minute is listed with the size counted so far.";
    }

    public void Dispose() => _cancel?.Dispose();

    public string ProgressText => string.Create(CultureInfo.InvariantCulture, $"{Progress:P0}");

    /// <summary>Notes when each running name was first seen; the oldest one still running is what the hint names.</summary>
    private void Track(ScanProgress value)
    {
        DateTimeOffset now = Clock();
        if (_phase != value.Phase)
        {
            _runningSince.Clear();
            _phase = value.Phase;
        }

        var running = new HashSet<string>(value.Running, StringComparer.Ordinal);
        foreach (string gone in _runningSince.Keys.Where(k => !running.Contains(k)).ToList())
        {
            _runningSince.Remove(gone);
        }

        foreach (string name in value.Running)
        {
            _runningSince.TryAdd(name, now);
        }

        // Oldest first; on a tie the order of the event (longest-running first) decides.
        string? oldest = null;
        foreach (string name in value.Running)
        {
            if (oldest is null || _runningSince[name] < _runningSince[oldest])
            {
                oldest = name;
            }
        }

        OldestRunning = oldest;
        OldestRunningSince = oldest is null ? null : _runningSince[oldest];
        Tick();
    }

    private void ClearRunning()
    {
        _runningSince.Clear();
        _phase = null;
        OldestRunning = null;
        OldestRunningSince = null;
        StallHint = null;
    }
}
