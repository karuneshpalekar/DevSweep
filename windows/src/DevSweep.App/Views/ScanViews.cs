using System.Globalization;
using DevSweep.App.Design;
using DevSweep.App.Toolkit;
using DevSweep.App.ViewModels;
using DevSweep.App.ViewModels.Text;
using DevSweep.Core.Scanning;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace DevSweep.App.Views;

/// <summary>"Scan again" (Ctrl+R) and "Stop scan" in every page header.</summary>
internal static class ScanButtons
{
    public static UIElement Build(ScanViewModel scan, Subscriptions subs)
    {
        Button again = Ui.Button("Scan again", () => _ = scan.ScanAsync());
        again.KeyboardAccelerators.Add(new KeyboardAccelerator { Key = Windows.System.VirtualKey.R, Modifiers = Windows.System.VirtualKeyModifiers.Control });
        Ui.Tip(again, "Scan again (Ctrl+R). Scans only look; nothing changes.");
        Button stop = Ui.Button("Stop scan", scan.Cancel);
        subs.On(scan, nameof(ScanViewModel.IsScanning), () =>
        {
            Ui.Show(again, !scan.IsScanning);
            Ui.Show(stop, scan.IsScanning);
        });
        return Ui.H(8, again, stop);
    }
}

/// <summary>
/// What the scan is doing, the Mac's way: one status line and, when a check takes long, a calm hint. No list of checks and no progress
/// bar (each check's result is in the scan report: Settings, Troubleshooting, Copy scan report).
/// </summary>
internal static class ScanStatusView
{
    /// <summary>How often the slow-check hint looks at the clock while a scan runs.</summary>
    private static readonly TimeSpan HintTick = TimeSpan.FromSeconds(2);

    /// <summary>The first scan, nothing to show yet: a large ring, "Scanning…", the status line and the hint (the Mac's NotScannedView).</summary>
    public static LoadingState FirstScan(ScanViewModel scan, Subscriptions subs)
    {
        var state = new LoadingState("Scanning…", scan.Status, large: true, minHeight: 420);
        subs.On(scan, nameof(ScanViewModel.Status), () => state.SetStatus(scan.Status));
        subs.On(scan, nameof(ScanViewModel.StallHint), () => state.SetHint(scan.StallHint));
        KeepHintCurrent(scan, subs);
        return state;
    }

    /// <summary>A scan running with something else on screen (Home): a small ring, "Scanning · status", and the hint under it.</summary>
    public static UIElement Inline(ScanViewModel scan, Subscriptions subs)
    {
        TextBlock status = Ui.Secondary(string.Empty);
        status.MaxLines = 1;
        status.TextTrimming = TextTrimming.CharacterEllipsis;
        status.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetLiveSetting(status, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite);
        TextBlock hintText = Ui.Text(string.Empty);
        var hint = new Border { Style = Ui.Style("DsWarningBox"), Child = hintText, MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left };
        StackPanel panel = Ui.V(Tokens.Space2, Ui.H(Tokens.Space2, Ds.Ring(LoadingState.Small), status), hint);
        subs.On(scan, null, () =>
        {
            Ui.Show(panel, scan.IsScanning);
            status.Text = "Scanning · " + scan.Status;
            hintText.Text = scan.StallHint ?? string.Empty;
            Ui.Show(hint, scan.StallHint is not null);
        });
        KeepHintCurrent(scan, subs);
        return panel;
    }

    /// <summary>Looks at the clock every couple of seconds while scanning. Not in screenshot mode: the tour moves the clock itself.</summary>
    private static void KeepHintCurrent(ScanViewModel scan, Subscriptions subs)
    {
        if (Motion.Screenshots)
        {
            return;
        }

        var timer = new DispatcherTimer { Interval = HintTick };
        timer.Tick += (_, _) => scan.Tick();
        subs.On(scan, nameof(ScanViewModel.IsScanning), () =>
        {
            if (scan.IsScanning)
            {
                timer.Start();
            }
            else
            {
                timer.Stop();
            }
        });
        subs.Add(timer.Stop);
    }
}

/// <summary>The scan report (Mac 0.9.6): summary, per-check outcome, timings, partial sizes and folders not readable.</summary>
internal static class ScanReportView
{
    public static UIElement Build(ScanReport report, bool expanded)
    {
        var details = new StackPanel { Spacing = 4 };
        foreach (IGrouping<string, CheckReport> category in report.Checks.GroupBy(c => c.Category).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            details.Children.Add(new Border { Padding = new Thickness(0, 8, 0, 0), Child = Ui.Heading(Title(category.Key)) });
            foreach (CheckReport check in category.OrderBy(c => c.Title, StringComparer.Ordinal))
            {
                TextBlock result = Ui.Text(Result(report, check), check.Outcome is CheckOutcome.TimedOut or CheckOutcome.Failed ? "DsWarningText" : "DsSecondary");
                result.TextWrapping = TextWrapping.NoWrap;
                TextBlock time = Ui.Caption(Timing(check));
                time.Width = 150;
                time.TextAlignment = TextAlignment.Right;
                UIElement row = Ui.Row(Ui.H(8, Ui.Icon(Glyph(check.Outcome), 12), Ui.Text(check.Title, maxLines: 1)), result, time);
                details.Children.Add(row);
                if (check.Error is { } error)
                {
                    details.Children.Add(Ui.Caption("    " + error));
                }

                foreach (string folder in check.AccessDenied.Take(3))
                {
                    details.Children.Add(Ui.Caption($"    Couldn't read {folder}, so anything there wasn't counted."));
                }
            }
        }

        var expander = new Expander
        {
            Header = "What each check found",
            Content = details,
            IsExpanded = expanded,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
        };
        AutomationProperties.SetName(expander, "What each check found");
        var lines = new List<UIElement> { Ui.Secondary(report.Summary) };
        lines.Add(Ui.Caption(string.Create(CultureInfo.InvariantCulture,
            $"{(report.Mode == SizeMode.Overview ? "Overview sizes (alternate data streams not counted; Review measures exactly)" : "Exact sizes")} · measuring took {ScanReport.Duration(report.MeasuringSeconds)} · checks are skipped after {report.CheckTimeoutSeconds:0} s")));
        if (report.SharedBetweenFindingsBytes > 0 || report.NestedBytes > 0)
        {
            lines.Add(Ui.Caption($"Counted once in the total: {SizeLabels.Size(report.SharedBetweenFindingsBytes)} hard-linked into several items, {SizeLabels.Size(report.NestedBytes)} inside other items."));
        }

        foreach (string folder in report.AccessDenied.Take(5))
        {
            lines.Add(Ui.H(8, Ui.Icon("", 12), Ui.Caption($"Windows didn't let DevSweep read {folder}, so anything there wasn't checked. DevSweep never changes permissions.")));
        }

        foreach (Core.Rules.RuleError error in report.RuleErrors.Take(5))
        {
            lines.Add(Ui.Text(error.ToString(), "DsCriticalText"));
        }

        if (report.Disabled.Count > 0)
        {
            lines.Add(Ui.Caption("Turned off: " + string.Join(", ", report.Disabled)));
        }

        lines.Add(expander);
        return Ui.V(8, [.. lines]);
    }

    private static string Title(string yamlName)
        => Core.Rules.Categories.TryParse(yamlName, out Core.Rules.Category category) ? Core.Rules.Categories.Title(category) : yamlName;

    private static string Glyph(CheckOutcome outcome) => outcome switch
    {
        CheckOutcome.Found => "",
        CheckOutcome.NothingFound => "",
        _ => "",
    };

    private static string Result(ScanReport report, CheckReport check)
    {
        string text = check.Outcome switch
        {
            CheckOutcome.Found => Words.Count(check.Found, "item") + " found",
            CheckOutcome.NothingFound => "Nothing found",
            CheckOutcome.TimedOut => string.Create(CultureInfo.InvariantCulture, $"Skipped, took over {report.CheckTimeoutSeconds:0} s"),
            _ => "Failed",
        };
        if (check.PartialSizes > 0)
        {
            text += $" · {check.PartialSizes} only partly measured";
        }

        if (check.AccessDenied.Count > 0)
        {
            text += " · " + Words.Count(check.AccessDenied.Count, "folder") + " not readable";
        }

        return text;
    }

    private static string Timing(CheckReport check)
        => string.Create(CultureInfo.InvariantCulture, $"{check.Seconds:0.00} s + {check.MeasureSeconds:0.00} s measuring");
}
