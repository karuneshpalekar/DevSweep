using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace DevSweep.App.Pages;

/// <summary>
/// Everything the scan found, safest first. Ticking an item adds it to the
/// plan; Review shows the plan once more before anything changes.
/// </summary>
public sealed partial class CleanUpPage : Page
{
    readonly AppState state = AppState.Shared;
    Finding? shown;

    public CleanUpPage() => InitializeComponent();

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        state.Changed += OnStateChanged;
        Build();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e) => state.Changed -= OnStateChanged;

    void OnStateChanged() => DispatcherQueue.TryEnqueue(Build);

    void Build()
    {
        List.Children.Clear();
        var scan = state.LastScan;
        if (scan == null || scan.Findings.Count == 0)
        {
            List.Children.Add(new TextBlock
            {
                Text = scan == null ? "Scan from Home to see what can be cleaned." : "Nothing to clean. Your PC is tidy.",
                TextWrapping = TextWrapping.Wrap,
            });
            UpdateSelection();
            return;
        }
        foreach (var group in FindingGroup.Of(scan.Findings))
        {
            List.Children.Add(new TextBlock
            {
                Text = group.Header, Style = (Style)Application.Current.Resources["SubtitleTextBlockStyle"], Margin = new Thickness(0, 12, 0, 0),
            });
            List.Children.Add(new TextBlock { Text = group.Risk.Summary, Opacity = 0.7, TextWrapping = TextWrapping.Wrap });
            foreach (var f in group.Findings) List.Children.Add(Row(f));
        }
        UpdateSelection();
        if (shown != null) ShowDetails(scan.Findings.FirstOrDefault(f => f.Id == shown.Id));
    }

    UIElement Row(Finding f)
    {
        var box = new CheckBox { IsChecked = state.Selected.Contains(f.Id), VerticalAlignment = VerticalAlignment.Center, MinWidth = 0 };
        box.Checked += (_, _) => { state.Selected.Add(f.Id); UpdateSelection(); };
        box.Unchecked += (_, _) => { state.Selected.Remove(f.Id); UpdateSelection(); };
        var text = new StackPanel();
        text.Children.Add(new TextBlock { Text = f.Title, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        text.Children.Add(new TextBlock { Text = f.Subtitle, Opacity = 0.7, TextTrimming = TextTrimming.CharacterEllipsis });
        if (f.BlockingApps.Count > 0)
            text.Children.Add(new TextBlock { Text = $"{string.Join(", ", f.BlockingApps)} is open. It has to quit first.", Foreground = Brush("SystemFillColorCautionBrush") });
        var size = new TextBlock { Text = f.SizeText, VerticalAlignment = VerticalAlignment.Center };
        var grid = new Grid { ColumnSpacing = 8, Padding = new Thickness(8), CornerRadius = new CornerRadius(6) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(text, 1);
        Grid.SetColumn(size, 2);
        grid.Children.Add(box);
        grid.Children.Add(text);
        grid.Children.Add(size);
        var button = new Button
        {
            Content = grid, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Background = Brush("CardBackgroundFillColorDefaultBrush"), Padding = new Thickness(0),
        };
        button.Click += (_, _) => ShowDetails(f);
        return button;
    }

    void ShowDetails(Finding? f)
    {
        shown = f;
        Details.Children.Clear();
        if (f == null) return;
        Details.Children.Add(new TextBlock { Text = f.Title, Style = (Style)Application.Current.Resources["SubtitleTextBlockStyle"], TextWrapping = TextWrapping.Wrap });
        Details.Children.Add(new TextBlock { Text = $"{f.SizeText} · {f.RiskInfo.Title}", Opacity = 0.7 });
        Section("What it is", f.Explanation.What);
        Section("Why it's big", f.Explanation.Why);
        Section("If you remove it", f.Explanation.IfDeleted);
        Section("You won't lose", f.Explanation.WontLose);
        Section("Before you start", f.Explanation.Before);
        Section("To undo", f.Explanation.Undo);
        Section("Better", f.Explanation.Better);

        if (f.Checks.Count > 0)
        {
            Details.Children.Add(Heading("What was checked"));
            foreach (var c in f.Checks)
                Details.Children.Add(new TextBlock
                {
                    Text = (c.IsWarning ? "⚠ " : "✓ ") + c.Text, TextWrapping = TextWrapping.Wrap,
                    Foreground = c.IsWarning ? Brush("SystemFillColorCautionBrush") : Brush("TextFillColorPrimaryBrush"),
                });
        }

        if (f.Parts is { Count: > 0 } parts)
        {
            Details.Children.Add(Heading($"Choose which {parts[0].Kind}"));
            var excluded = state.ExcludedParts.TryGetValue(f.Id, out var set) ? set : state.ExcludedParts[f.Id] = new();
            foreach (var p in parts)
            {
                var box = new CheckBox { Content = $"{p.Title} · {Sizes.Format(p.Size)}", IsChecked = !excluded.Contains(p.Path) };
                ToolTipService.SetToolTip(box, p.Subtitle);
                box.Checked += (_, _) => { excluded.Remove(p.Path); UpdateSelection(); };
                box.Unchecked += (_, _) => { excluded.Add(p.Path); UpdateSelection(); };
                Details.Children.Add(box);
            }
        }

        if (f.Actions.Count > 1)
        {
            Details.Children.Add(Heading("How"));
            var choice = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
            foreach (var a in f.Actions) choice.Items.Add(new ComboBoxItem { Content = a.DisplayLabel, Tag = a });
            var current = state.ChosenAction.GetValueOrDefault(f.Id) ?? f.DefaultAction;
            choice.SelectedIndex = Math.Max(0, f.Actions.IndexOf(current!));
            var detail = new TextBlock { Text = current?.DisplayDetail, Opacity = 0.7, TextWrapping = TextWrapping.Wrap };
            choice.SelectionChanged += (_, _) =>
            {
                var a = (CleanAction)((ComboBoxItem)choice.SelectedItem).Tag;
                state.ChosenAction[f.Id] = a;
                detail.Text = a.DisplayDetail;
            };
            Details.Children.Add(choice);
            Details.Children.Add(detail);
        }
        else if (f.DefaultAction is { } only)
        {
            Details.Children.Add(Heading(only.DisplayLabel));
            Details.Children.Add(new TextBlock { Text = only.DisplayDetail, Opacity = 0.7, TextWrapping = TextWrapping.Wrap });
            if (only.Kind == "manual" && only.Command is { } cmds)
                Details.Children.Add(new TextBox { Text = string.Join(Environment.NewLine, cmds), IsReadOnly = true, AcceptsReturn = true, FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Cascadia Mono, Consolas") });
        }

        var paths = new TextBlock { Text = string.Join(Environment.NewLine, f.Paths.Take(6)) + (f.Paths.Count > 6 ? $"{Environment.NewLine}and {f.Paths.Count - 6} more" : ""), Opacity = 0.7, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
        Details.Children.Add(Heading("Where"));
        Details.Children.Add(paths);

        var ignore = new HyperlinkButton { Content = "Always ignore this item" };
        ignore.Click += async (_, _) =>
        {
            await state.Cli.IgnoreAsync(f.Id);
            state.Selected.Remove(f.Id);
            await state.ScanAsync();
        };
        Details.Children.Add(ignore);
    }

    void Section(string title, string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        Details.Children.Add(Heading(title));
        Details.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true });
    }

    static TextBlock Heading(string text) => new() { Text = text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 6, 0, 0) };

    static Microsoft.UI.Xaml.Media.Brush Brush(string key) => (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources[key];

    void UpdateSelection()
    {
        var plan = state.BuildPlan();
        SelectionText.Text = plan.Items.Count == 0 ? "Tick items to clean them." : $"{plan.Items.Count} selected · {Sizes.Format(plan.Size)}";
        ReviewButton.IsEnabled = plan.Items.Count > 0;
    }

    void OnSelectSafe(object sender, RoutedEventArgs e)
    {
        foreach (var f in state.LastScan?.Findings ?? new())
            if (f.Risk == "rebuilds" && f.DefaultAction?.Kind != "manual") state.Selected.Add(f.Id);
        Build();
    }

    async void OnReview(object sender, RoutedEventArgs e)
    {
        var plan = state.BuildPlan();
        var dialog = new ReviewDialog(plan) { XamlRoot = XamlRoot };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        var outcomes = await dialog.RunAsync();
        state.Selected.Clear();
        var failed = outcomes.Where(o => !o.Succeeded).ToList();
        var freed = outcomes.Sum(o => o.Freed);
        var done = new ContentDialog
        {
            XamlRoot = XamlRoot, CloseButtonText = "OK",
            Title = failed.Count == 0 ? $"Freed {Sizes.Format(freed)}" : $"Freed {Sizes.Format(freed)}, {failed.Count} item{(failed.Count == 1 ? "" : "s")} skipped",
            Content = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                Text = failed.Count == 0
                    ? "Done. Items moved to the Recycle Bin can be restored from History."
                    : string.Join(Environment.NewLine + Environment.NewLine, failed.Select(o => o.Message)),
            },
        };
        await done.ShowAsync();
        await state.ScanAsync();
    }
}
