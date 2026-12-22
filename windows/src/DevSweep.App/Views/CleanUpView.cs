using DevSweep.App.Design;
using DevSweep.App.Toolkit;
using DevSweep.App.ViewModels;
using DevSweep.App.ViewModels.Text;
using DevSweep.Core.Cleaning;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace DevSweep.App.Views;

/// <summary>
/// Clean up: filter by kind, grouped by risk, size with its confidence, selection, ⓘ inspector, Review. Also Clean up, Ignored (the
/// sidebar's Ignored row or the "N ignored" link): what's left out of every scan, with Stop ignoring; and the Undo notice after Always ignore.
/// </summary>
internal static class CleanUpView
{
    public static UIElement Build(MainViewModel model, Subscriptions subs, MainWindow window)
    {
        CleanUpViewModel vm = model.CleanUp;
        TextBlock subtitle = Ui.Secondary(string.Empty);
        var filters = new Border();
        var search = new AutoSuggestBox { PlaceholderText = "Search", Width = 240, QueryIcon = new SymbolIcon(Symbol.Find) };
        AutomationProperties.SetName(search, "Search Clean up");
        search.TextChanged += (_, _) => vm.Search = search.Text;
        var list = new StackPanel { Spacing = Tokens.Space6 };
        var groupLinks = new List<(HyperlinkButton Link, RiskGroup Group)>();

        // The first scan shows one loading state (ring, "Scanning…", one status line, the slow-check hint); a scan with results on screen
        // keeps them and shows a small ring after the subtitle ("· scanning again"). No list of checks, as on the Mac.
        LoadingState firstScan = ScanStatusView.FirstScan(model.Scan, subs);
        StackPanel subtitleLine = Ds.BusySubtitle(subtitle, out ProgressRing scanningAgain);
        HyperlinkButton ignoredLink = Ui.Link(vm.IgnoredLinkText, vm.ShowIgnored, "See what's left out of scans, and bring it back");
        Ui.Tip(ignoredLink, "See what's left out of scans, and bring it back");
        UIElement commands = Ds.CommandBar(filters, search, ignoredLink);
        StackPanel page = Ui.V(Tokens.Space4,
            Ds.PageHeader("Clean up", subtitleLine, ScanButtons.Build(model.Scan, subs)),
            commands,
            list);
        void ShowCommands()
        {
            Ui.Show(scanningAgain, model.Scan.IsScanning && model.Scan.HasScanned);
            Ui.Show(commands, model.Scan.HasScanned && !vm.ShowingIgnored);
            Ui.Show(ignoredLink, vm.IgnoredCount > 0);
            ignoredLink.Content = vm.IgnoredLinkText;
            AutomationProperties.SetName(ignoredLink, vm.IgnoredLinkText + ": see what's left out of scans, and bring it back");
        }

        subs.On(model.Scan, null, ShowCommands);
        subs.On(vm, nameof(CleanUpViewModel.ShowingIgnored), ShowCommands);
        subs.On(vm, nameof(CleanUpViewModel.IgnoredCount), ShowCommands);

        var column = new Grid();
        column.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        column.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        column.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        column.Children.Add(Ds.PageScroll(page));
        var undo = new Border { Padding = new Thickness(Tokens.PageGutter, Tokens.Space2, Tokens.PageGutter, Tokens.Space2) };
        Grid.SetRow(undo, 1);
        column.Children.Add(undo);
        UIElement bar = SelectionBar(vm);
        Grid.SetRow((FrameworkElement)bar, 2);
        column.Children.Add(bar);
        subs.On(vm, nameof(CleanUpViewModel.JustIgnored), () => RenderUndo(vm, undo));

        var panel = new SidePanel(
            column,
            (key, panelSubs) => vm.All.FirstOrDefault(f => f.Id == key) is { } item ? InspectorView.Build(model, item, panelSubs, window) : new Grid(),
            "Details")
        {
            Closed = () => vm.Inspected = null,
        };
        subs.Add(panel.Dispose);
        window.ActivePanel = panel;
        subs.Add(() =>
        {
            if (ReferenceEquals(window.ActivePanel, panel))
            {
                window.ActivePanel = null;
            }
        });

        subs.On(vm, nameof(CleanUpViewModel.Subtitle), () => subtitle.Text = vm.Subtitle);
        subs.OnCollection(vm.Filters, () => RenderFilters(vm, filters));
        subs.On(vm, nameof(CleanUpViewModel.SelectedKind), () => RenderFilters(vm, filters));
        subs.OnCollection(vm.Groups, () => RenderList(model, vm, list, subs, groupLinks, firstScan));
        subs.On(vm, nameof(CleanUpViewModel.ShowingIgnored), () => RenderList(model, vm, list, subs, groupLinks, firstScan));
        subs.On(vm, nameof(CleanUpViewModel.IgnoredItems), () => RenderList(model, vm, list, subs, groupLinks, firstScan));
        subs.On(vm, nameof(CleanUpViewModel.IgnoredNote), () => RenderList(model, vm, list, subs, groupLinks, firstScan));
        // The scan report is not shown on this page; Settings, Troubleshooting has "Copy scan report".
        subs.On(model.Scan, nameof(ScanViewModel.Report), () => RenderList(model, vm, list, subs, groupLinks, firstScan));
        subs.On(model.Scan, nameof(ScanViewModel.IsScanning), () => RenderList(model, vm, list, subs, groupLinks, firstScan));
        subs.On(vm, nameof(CleanUpViewModel.SelectedCount), () =>
        {
            foreach ((HyperlinkButton link, RiskGroup group) in groupLinks)
            {
                link.Content = GroupLinkText(group);
            }
        });
        subs.On(vm, nameof(CleanUpViewModel.Inspected), () => panel.Select(vm.Inspected?.Id));
        void ShowBar() => Ui.Show(bar, model.Scan.HasScanned && vm.All.Count > 0 && !vm.ShowingIgnored);
        subs.On(vm, nameof(CleanUpViewModel.SelectedCount), ShowBar);
        subs.On(vm, nameof(CleanUpViewModel.ShowingIgnored), ShowBar);
        subs.On(model.Scan, null, ShowBar);
        return panel.Root;
    }

    /// <summary>Right after Always ignore: what happened, and Undo (the Mac's bar above the selection bar).</summary>
    private static void RenderUndo(CleanUpViewModel vm, Border host)
    {
        if (vm.JustIgnored is not { } row)
        {
            host.Child = null;
            host.Visibility = Visibility.Collapsed;
            return;
        }

        InfoBar notice = Ds.Banner(BannerKind.Info, $"{row.Title} will be left out of every scan.", actionLabel: "Undo", action: vm.UndoIgnore);
        notice.IsClosable = true;
        notice.CloseButtonClick += (_, _) => vm.DismissUndo();
        if (notice.ActionButton is ButtonBase undo)
        {
            AutomationProperties.SetName(undo, $"Undo: show {row.Title} in Clean up again");
        }

        host.Child = notice;
        host.Visibility = Visibility.Visible;
    }

    /// <summary>Clean up, Ignored: everything left out of scans by name, with Stop ignoring (works before any scan).</summary>
    private static void RenderIgnored(CleanUpViewModel vm, StackPanel list)
    {
        if (vm.IgnoredNote is { } note)
        {
            list.Children.Add(Ds.Banner(BannerKind.Info, note));
        }

        IReadOnlyList<IgnoredRow> items = vm.IgnoredItems;
        if (items.Count == 0)
        {
            list.Children.Add(Ds.Card(Ds.EmptyState(Icons.Hidden, "Nothing ignored", "To leave something out of every scan, right-click it in Clean up and choose Always ignore. It moves here, so you can bring it back.")));
            return;
        }

        var rows = new List<UIElement>();
        foreach (IgnoredRow item in items)
        {
            FontIcon icon = Ui.Icon(Icons.Hidden, 16);
            Ui.Tint(icon, "TextFillColorSecondaryBrush");
            icon.VerticalAlignment = VerticalAlignment.Center;
            TextBlock detail = Ui.Caption(item.Detail);
            detail.MaxLines = 1;
            detail.TextTrimming = TextTrimming.CharacterEllipsis;
            StackPanel text = Ui.V(0, Ui.Text(item.Title, "DsStrong", maxLines: 1), detail);
            text.VerticalAlignment = VerticalAlignment.Center;
            Ui.Tip(text, item.InLastScan ? item.Detail : item.Detail + ". Not in the last scan, so it shows again after the next one.");
            Button stop = Ui.Button("Stop ignoring", () => vm.StopIgnoring(item), $"Stop ignoring {item.Title}");
            stop.VerticalAlignment = VerticalAlignment.Center;
            var line = new Grid { ColumnSpacing = Tokens.Space3, Padding = new Thickness(Tokens.Space3, Tokens.Space2, Tokens.Space3, Tokens.Space2) };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(text, 1);
            Grid.SetColumn(stop, 2);
            line.Children.Add(icon);
            line.Children.Add(text);
            line.Children.Add(stop);
            AutomationProperties.SetName(line, $"{item.Title}, {item.Detail}");
            rows.Add(line);
        }

        Grid header = Ui.Row(Ui.H(Tokens.Space3, Ui.Text("Left out of every scan", "DsStrong"), Ui.Secondary(Words.Items(items.Count))));
        header.Margin = new Thickness(Tokens.Space1, 0, Tokens.Space1, 0);
        list.Children.Add(Ui.V(Tokens.Space2, header, Ds.RowsCard(rows)));
        list.Children.Add(Ui.Caption("DevSweep doesn't list or measure these. Stop ignoring shows an item in Clean up again right away when the last scan found it; otherwise it shows after the next scan."));
    }

    private static string GroupLinkText(RiskGroup group)
        => group.Items.Where(i => i.CanSelect).All(i => i.IsSelected) ? "Deselect all" : "Select all";

    private static void RenderFilters(CleanUpViewModel vm, Border filters)
    {
        if (vm.All.Count == 0)
        {
            Ui.Fill(filters, null);
            return;
        }

        var chips = new List<UIElement>();
        foreach (KindFilter filter in vm.Filters)
        {
            chips.Add(Ds.Chip(filter.Title, filter.Detail, filter.Kind == vm.SelectedKind, $"Show {filter.Title}, {filter.Detail}", () => vm.SelectedKind = filter.Kind));
        }

        Ui.Fill(filters, FlowButtons.Build([.. chips]));
    }

    private static void RenderList(MainViewModel model, CleanUpViewModel vm, StackPanel list, Subscriptions subs, List<(HyperlinkButton Link, RiskGroup Group)> groupLinks, LoadingState firstScan)
    {
        list.Children.Clear();
        groupLinks.Clear();
        if (vm.ShowingIgnored)
        {
            RenderIgnored(vm, list);
            return;
        }

        if (!model.Scan.HasScanned)
        {
            list.Children.Add(model.Scan.IsScanning
                ? firstScan.Root
                : Ds.Card(Ds.EmptyState(Icons.CleanUp, "Not scanned yet", "Scan to see what's safe to clean on this PC. Nothing changes until you review and confirm.", Ui.Button("Scan now", () => _ = model.Scan.ScanAsync(), accent: true))));
            return;
        }

        if (vm.Groups.Count == 0)
        {
            list.Children.Add(Ds.Card(vm.All.Count == 0
                ? Ds.EmptyState(Icons.CheckCircle, "Nothing to clean", "DevSweep didn't find anything to clean. Every check below ran.")
                : Ds.EmptyState(Icons.Search, "Nothing matches", "Try another filter or search.")));
            return;
        }

        foreach (RiskGroup group in vm.Groups)
        {
            var rows = new List<UIElement>();
            foreach (FindingViewModel item in group.Items)
            {
                rows.Add(Row(vm, item, subs));
            }

            HyperlinkButton? all = group.CanSelectAll
                ? Ui.Link(GroupLinkText(group), () => CleanUpViewModel.ToggleGroup(group), $"Select or deselect all {group.Title} items")
                : null;
            if (all is not null)
            {
                groupLinks.Add((all, group));
            }

            Grid header = Ui.Row(Ui.H(Tokens.Space3, Ds.StatusTag(group.Title, group.Tone, group.Summary), Ui.Secondary(group.Detail)), all);
            header.Margin = new Thickness(Tokens.Space1, 0, Tokens.Space1, 0);
            list.Children.Add(Ui.V(Tokens.Space2, header, Ds.RowsCard(rows)));
        }
    }

    private static UIElement Row(CleanUpViewModel vm, FindingViewModel item, Subscriptions subs)
    {
        var grid = new Grid { ColumnSpacing = Tokens.Space3 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });

        FrameworkElement select;
        if (item.CanSelect)
        {
            var box = new CheckBox { MinWidth = 0, IsChecked = item.IsSelected, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(box, $"Select {item.Title}");
            box.Checked += (_, _) => item.IsSelected = true;
            box.Unchecked += (_, _) => item.IsSelected = false;
            subs.On(item, nameof(FindingViewModel.IsSelected), () => box.IsChecked = item.IsSelected);
            select = box;
        }
        else
        {
            FontIcon lockIcon = Ui.Icon(Icons.Lock, 14);
            Ui.Tip(lockIcon, "You run the commands for this yourself; open the details to see them.");
            lockIcon.HorizontalAlignment = HorizontalAlignment.Center;
            lockIcon.VerticalAlignment = VerticalAlignment.Center;
            select = lockIcon;
        }

        grid.Children.Add(select);
        TextBlock subtitle = Ui.Caption(item.Subtitle);
        subtitle.MaxLines = 1;
        subtitle.TextTrimming = TextTrimming.CharacterEllipsis;
        StackPanel text = Ui.V(0, Ui.Text(item.Title, "DsStrong", maxLines: 1), subtitle);
        text.VerticalAlignment = VerticalAlignment.Center;
        Ui.Tip(text, item.Subtitle);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        StackPanel size = Ui.Size(item.SizeText, item.Badges, item.SizeTooltip);
        size.VerticalAlignment = VerticalAlignment.Center;
        if (size.Children[0] is TextBlock sizeText)
        {
            sizeText.Width = 72;
            sizeText.TextAlignment = TextAlignment.Right;
        }

        Grid.SetColumn(size, 2);
        grid.Children.Add(size);

        FrameworkElement action;
        if (item.Actions.Count > 1)
        {
            var combo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
            foreach (CleanAction choice in item.Actions)
            {
                combo.Items.Add(choice.DisplayLabel);
            }

            combo.SelectedIndex = Math.Max(0, item.Actions.ToList().IndexOf(item.ChosenAction));
            combo.SelectionChanged += (_, _) =>
            {
                if (combo.SelectedIndex >= 0)
                {
                    item.ChosenAction = item.Actions[combo.SelectedIndex];
                }
            };
            AutomationProperties.SetName(combo, $"What to do with {item.Title}");
            action = combo;
        }
        else
        {
            TextBlock label = Ui.Secondary(item.ChosenAction.DisplayLabel);
            label.TextWrapping = TextWrapping.NoWrap;
            label.TextTrimming = TextTrimming.CharacterEllipsis;
            Ui.Tip(label, item.ChosenAction.DisplayLabel);
            action = label;
        }

        action.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(action, 3);
        grid.Children.Add(action);
        Button info = Ui.IconButton(Icons.Info, $"Explain {item.Title}: what happens if I clean this?", () => vm.Inspect(item));
        info.HorizontalAlignment = HorizontalAlignment.Center;
        info.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(info, 4);
        grid.Children.Add(info);

        var row = new ListRow(grid, () => vm.Inspect(item), tabStop: false);
        subs.On(vm, nameof(CleanUpViewModel.Inspected), () => row.Selected = vm.Inspected?.Id == item.Id);
        var menu = new MenuFlyout();
        var reveal = new MenuFlyoutItem { Text = "Show in File Explorer", IsEnabled = item.Finding.Paths.Count > 0 };
        reveal.Click += (_, _) => Shell.Reveal(item.Finding.Paths[0]);
        var ignore = new MenuFlyoutItem { Text = "Always ignore" };
        ignore.Click += (_, _) => vm.Ignore(item);
        menu.Items.Add(reveal);
        menu.Items.Add(ignore);
        row.ContextFlyout = menu;
        AutomationProperties.SetName(row.Root, $"{item.Title}, {item.SizeText}");
        return row.Root;
    }

    private static UIElement SelectionBar(CleanUpViewModel vm)
    {
        TextBlock text = Ui.Secondary(vm.SelectionText);
        Button clear = Ui.Button("Clear selection", vm.ClearSelection);
        Button review = Ui.Button("Review 0 items", vm.Review, accent: true);
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(CleanUpViewModel.SelectionText) or nameof(CleanUpViewModel.SelectedCount))
            {
                text.Text = vm.SelectionText;
                review.Content = $"Review {Words.Items(vm.SelectedCount)}";
                AutomationProperties.SetName(review, (string)review.Content);
                review.IsEnabled = vm.SelectedCount > 0;
                Ui.Show(clear, vm.SelectedCount > 0);
            }
        };
        review.IsEnabled = vm.SelectedCount > 0;
        Ui.Show(clear, vm.SelectedCount > 0);
        var bar = new Border
        {
            Style = Ui.Style("DsCard"),
            CornerRadius = new CornerRadius(0),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(Tokens.PageGutter, Tokens.Space3, Tokens.PageGutter, Tokens.Space3),
            Child = Ui.Row(text, clear, review),
        };
        return bar;
    }
}
