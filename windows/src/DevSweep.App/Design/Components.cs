using DevSweep.App.Toolkit;
using DevSweep.App.ViewModels.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;

namespace DevSweep.App.Design;

/// <summary>How serious a <see cref="Ds.Banner"/> is.</summary>
internal enum BannerKind
{
    Info,
    Warning,
    Critical,
}

/// <summary>The building blocks every screen is made of (see windows/docs/p0-design-system.md). Built in code, themed by ThemeResource styles.</summary>
internal static class Ds
{
    /// <summary>The page's title, a one-line status under it, and the page's main actions at the end.</summary>
    public static Grid PageHeader(string title, UIElement subtitle, params UIElement?[] actions)
    {
        TextBlock heading = Ui.Text(title, "DsTitle", 1);
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level1);
        Grid row = Ui.Row(Ui.V(Tokens.Space1, heading, subtitle), actions);
        row.ColumnSpacing = Tokens.Space3;
        return row;
    }

    /// <summary>A rounded surface with a hairline border.</summary>
    public static Border Card(UIElement child, double padding = Tokens.Space4)
    {
        Border card = Ui.Card(child);
        card.Padding = Tokens.Pad(padding);
        return card;
    }

    /// <summary>A small coloured label ("Rebuilds itself", "Grew", "Cleaned"), optionally with a tooltip that says what it means.</summary>
    public static Border StatusTag(string text, Tone tone, string? tooltip = null) => Ui.Badge(text, tone, tooltip);

    /// <summary>A message across the width of a page or panel (the system InfoBar: wraps, themed, announced to screen readers).</summary>
    public static InfoBar Banner(BannerKind kind, string text, string? title = null, string? actionLabel = null, Action? action = null)
    {
        var bar = new InfoBar
        {
            Severity = kind switch
            {
                BannerKind.Warning => InfoBarSeverity.Warning,
                BannerKind.Critical => InfoBarSeverity.Error,
                _ => InfoBarSeverity.Informational,
            },
            Title = title ?? string.Empty,
            Message = text,
            IsOpen = true,
            IsClosable = false,
        };
        AutomationProperties.SetName(bar, title is null ? text : title + ". " + text);
        if (actionLabel is not null && action is not null)
        {
            var button = new Button { Content = actionLabel };
            AutomationProperties.SetName(button, actionLabel);
            button.Click += (_, _) => action();
            bar.ActionButton = button;
        }

        return bar;
    }

    /// <summary>The "nothing here yet" state: an icon, a title, a sentence and optional buttons.</summary>
    public static UIElement EmptyState(string glyph, string title, string text, params UIElement?[] actions)
    {
        FontIcon icon = Ui.Icon(glyph, 32);
        Ui.Tint(icon, "TextFillColorTertiaryBrush");
        TextBlock heading = Ui.Text(title, "DsSubtitle");
        heading.TextAlignment = TextAlignment.Center;
        TextBlock body = Ui.Secondary(text);
        body.TextAlignment = TextAlignment.Center;
        body.MaxWidth = 420;
        StackPanel panel = Ui.V(Tokens.Space2, icon, heading, body);
        panel.HorizontalAlignment = HorizontalAlignment.Center;
        panel.Padding = Tokens.Pad(Tokens.Space6);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        if (actions.Any(a => a is not null))
        {
            panel.Children.Add(new Border { Margin = new Thickness(0, Tokens.Space2, 0, 0), HorizontalAlignment = HorizontalAlignment.Center, Child = FlowButtons.Build(actions) });
        }

        return panel;
    }

    /// <summary>
    /// The system progress ring at one of three sizes (<see cref="LoadingState.Large"/>, <see cref="LoadingState.Normal"/>,
    /// <see cref="LoadingState.Small"/>). It stops spinning when Windows animation effects are off; in screenshot mode it is drawn as a
    /// still arc so every shot is the same.
    /// </summary>
    public static ProgressRing Ring(double size = LoadingState.Small)
    {
        var ring = new ProgressRing { IsActive = true, Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
        if (Motion.Screenshots)
        {
            ring.IsIndeterminate = false;
            ring.Minimum = 0;
            ring.Maximum = 100;
            ring.Value = 30;
        }

        AutomationProperties.SetAccessibilityView(ring, AccessibilityView.Raw);
        return ring;
    }

    /// <summary>
    /// A page subtitle with a small ring after it, shown while the page refreshes and keeps its content (the Mac's "· scanning again"
    /// with a small spinner). The caller shows and hides <paramref name="ring"/>.
    /// </summary>
    public static StackPanel BusySubtitle(TextBlock subtitle, out ProgressRing ring)
    {
        ArgumentNullException.ThrowIfNull(subtitle);
        ring = Ring(LoadingState.Small);
        ring.Visibility = Visibility.Collapsed;
        subtitle.VerticalAlignment = VerticalAlignment.Center;
        return Ui.H(Tokens.Space2, subtitle, ring);
    }

    /// <summary>One line of a checklist: a green tick for something that was checked, an amber warning for something to know.</summary>
    public static UIElement CheckRow(bool ok, string text)
    {
        FontIcon icon = Ui.Icon(ok ? Icons.CheckCircle : Icons.Warning, 14);
        Ui.Tint(icon, ok ? "SystemFillColorSuccessBrush" : "SystemFillColorCautionBrush");
        icon.VerticalAlignment = VerticalAlignment.Top;
        icon.Margin = new Thickness(0, 3, 0, 0);
        TextBlock label = Ui.Text(text, ok ? "DsBody" : "DsWarningText");
        var row = new Grid { ColumnSpacing = Tokens.Space2 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(label, 1);
        row.Children.Add(icon);
        row.Children.Add(label);
        AutomationProperties.SetName(row, (ok ? "Checked: " : "Warning: ") + text);
        return row;
    }

    /// <summary>The bar above a list: filter chips (or tabs) at the start, a search box and actions at the end. Wraps onto two lines when narrow.</summary>
    public static UIElement CommandBar(UIElement? filters, UIElement? search, params UIElement?[] actions)
    {
        var bar = new Grid { ColumnSpacing = Tokens.Space3, RowSpacing = Tokens.Space2 };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        bar.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        StackPanel end = Ui.H(Tokens.Space2);
        end.VerticalAlignment = VerticalAlignment.Center;
        if (search is not null)
        {
            end.Children.Add(search);
        }

        foreach (UIElement? action in actions)
        {
            if (action is not null)
            {
                end.Children.Add(action);
            }
        }

        if (filters is not null)
        {
            filters.SetValue(Grid.ColumnProperty, 0);
            bar.Children.Add(filters);
        }

        Grid.SetColumn(end, 1);
        bar.Children.Add(end);
        bar.SizeChanged += (_, e) =>
        {
            bool narrow = e.NewSize.Width < 820 && filters is not null;
            Grid.SetRow(end, narrow ? 1 : 0);
            Grid.SetColumn(end, narrow ? 0 : 1);
            Grid.SetColumnSpan(end, narrow ? 2 : 1);
        };
        return bar;
    }

    /// <summary>A filter chip row (a toggle per option); only one is on. Used for Clean up's kinds.</summary>
    public static ToggleButton Chip(string label, string? detail, bool selected, string automationName, Action click)
    {
        // Plain text blocks (no style foreground) so the text takes the button's own colour, white on the accent fill when the chip is on.
        var name = new TextBlock { Text = label, FontSize = 14 };
        UIElement content = detail is { Length: > 0 } ? Ui.H(Tokens.Space2, name, new TextBlock { Text = detail, FontSize = 12, Opacity = 0.85, VerticalAlignment = VerticalAlignment.Center }) : name;
        var chip = new ToggleButton
        {
            Content = content,
            IsChecked = selected,
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(Tokens.Space3, Tokens.Space1, Tokens.Space3, Tokens.Space1),
        };
        AutomationProperties.SetName(chip, automationName);
        chip.Click += (_, _) => click();
        return chip;
    }

    /// <summary>A segmented control: a few exclusive options in one rounded track (Mac pickers, Windows 11 look).</summary>
    public static FrameworkElement Segmented(IReadOnlyList<string> options, int selected, Action<int> changed, string automationName)
    {
        var strip = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        var buttons = new List<ToggleButton>();
        for (int i = 0; i < options.Count; i++)
        {
            int index = i;
            var button = new ToggleButton
            {
                Content = options[i],
                IsChecked = i == selected,
                CornerRadius = new CornerRadius(Tokens.RadiusSmall + 2),
                Padding = new Thickness(Tokens.Space3, Tokens.Space1, Tokens.Space3, Tokens.Space1),
                MinWidth = 64,
            };
            AutomationProperties.SetName(button, options[i]);
            button.Click += (_, _) =>
            {
                for (int k = 0; k < buttons.Count; k++)
                {
                    buttons[k].IsChecked = k == index;
                }

                changed(index);
            };
            buttons.Add(button);
            strip.Children.Add(button);
        }

        var track = new Border { Style = Ui.Style("DsSegmentTrack"), Child = strip, HorizontalAlignment = HorizontalAlignment.Left };
        AutomationProperties.SetName(track, automationName);
        return track;
    }

    /// <summary>Tabs: the system SelectorBar with one item per label.</summary>
    public static SelectorBar Tabs(IReadOnlyList<string> labels, int selected, Action<int> changed, string automationName)
    {
        var bar = new SelectorBar();
        for (int i = 0; i < labels.Count; i++)
        {
            var item = new SelectorBarItem { Text = labels[i], IsSelected = i == selected };
            AutomationProperties.SetName(item, labels[i]);
            bar.Items.Add(item);
        }

        AutomationProperties.SetName(bar, automationName);
        bar.SelectionChanged += (s, _) => changed(s.Items.IndexOf(s.SelectedItem));
        return bar;
    }

    /// <summary>A section heading above a group of rows (the Mac's small bold grey title).</summary>
    public static TextBlock SectionTitle(string text)
    {
        TextBlock block = Ui.Text(text, "DsStrong");
        AutomationProperties.SetHeadingLevel(block, AutomationHeadingLevel.Level2);
        return block;
    }

    /// <summary>A thin accent-free divider line between rows of a card.</summary>
    public static Border Divider() => Ui.Divider();

    /// <summary>A scrolling page: the 32 px gutter at the sides, 24 above and below.</summary>
    public static ScrollViewer PageScroll(UIElement content, double top = Tokens.Space6)
        => new()
        {
            Content = new Border { Padding = new Thickness(Tokens.PageGutter, top, Tokens.PageGutter, Tokens.Space6), Child = content },
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };

    /// <summary>A card of rows: the rows sit close together with hairlines between them.</summary>
    public static Border RowsCard(IEnumerable<UIElement> rows)
    {
        var stack = new StackPanel { Spacing = 0 };
        foreach (UIElement row in rows)
        {
            if (stack.Children.Count > 0)
            {
                stack.Children.Add(new Border { Height = 1, Margin = new Thickness(Tokens.Space3, 0, Tokens.Space3, 0), Style = Ui.Style("DsDivider") });
            }

            stack.Children.Add(row);
        }

        Border card = Ui.Card(stack);
        card.Padding = Tokens.Pad(Tokens.Space1);
        return card;
    }

    /// <summary>Two columns side by side, stacked when the page is narrower than <paramref name="breakpoint"/>.</summary>
    public static Grid TwoColumns(UIElement left, UIElement right, double breakpoint = 860, double rightWidth = 400)
    {
        var grid = new Grid { ColumnSpacing = Tokens.Space6, RowSpacing = Tokens.Space6 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(rightWidth) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.Children.Add(left);
        Grid.SetColumn((FrameworkElement)right, 1);
        grid.Children.Add(right);
        grid.SizeChanged += (_, e) =>
        {
            bool stacked = e.NewSize.Width < breakpoint;
            grid.ColumnDefinitions[1].Width = stacked ? new GridLength(0) : new GridLength(rightWidth);
            Grid.SetColumn((FrameworkElement)right, stacked ? 0 : 1);
            Grid.SetRow((FrameworkElement)right, stacked ? 1 : 0);
        };
        return grid;
    }
}

/// <summary>
/// The one loading state (the Mac's <c>NotScannedView</c> while it works): a centred ring, a title ("Scanning…", "Looking for your
/// projects…"), one status line and an optional calm hint under it. Used where a place loads for the first time and has nothing to show
/// yet; a refresh with content on screen keeps the content and shows a small ring in the header instead (<see cref="Ds.BusySubtitle"/>).
/// </summary>
internal sealed class LoadingState
{
    /// <summary>A first scan (the Mac's large spinner).</summary>
    public const double Large = 40;

    /// <summary>Other places loading for the first time.</summary>
    public const double Normal = 28;

    /// <summary>Beside a subtitle or a line of text.</summary>
    public const double Small = 16;

    /// <summary>The automation id of every loading state (the screenshot tour looks for it).</summary>
    public const string Id = "DsLoadingState";

    private readonly TextBlock _hintText;

    public LoadingState(string title, string status = "", bool large = false, double minHeight = 320)
    {
        Ring = Ds.Ring(large ? Large : Normal);
        Ring.HorizontalAlignment = HorizontalAlignment.Center;
        Title = Ui.Text(title, "DsSubtitle");
        Title.TextAlignment = TextAlignment.Center;
        Title.HorizontalAlignment = HorizontalAlignment.Center;
        Status = Ui.Secondary(status);
        Status.TextAlignment = TextAlignment.Center;
        Status.HorizontalAlignment = HorizontalAlignment.Center;
        Status.MaxWidth = 520;
        Status.MaxLines = 2;
        AutomationProperties.SetLiveSetting(Status, AutomationLiveSetting.Polite);
        Ui.Show(Status, status.Length > 0);

        FontIcon icon = Ui.Tint(Ui.Icon(Icons.Clock, 14), "SystemFillColorCautionBrush");
        icon.VerticalAlignment = VerticalAlignment.Top;
        icon.Margin = new Thickness(0, 3, 0, 0);
        _hintText = Ui.Text(string.Empty);
        var hintRow = new Grid { ColumnSpacing = Tokens.Space2 };
        hintRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        hintRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(_hintText, 1);
        hintRow.Children.Add(icon);
        hintRow.Children.Add(_hintText);
        Hint = new Border
        {
            Style = Ui.Style("DsWarningBox"),
            Child = hintRow,
            MaxWidth = 520,
            Margin = new Thickness(0, Tokens.Space3, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        AutomationProperties.SetLiveSetting(Hint, AutomationLiveSetting.Polite);
        Ui.Show(Hint, false);

        StackPanel stack = Ui.V(Tokens.Space3, Ring, Title, Status, Hint);
        stack.HorizontalAlignment = HorizontalAlignment.Center;
        stack.VerticalAlignment = VerticalAlignment.Center;
        stack.Padding = Tokens.Pad(Tokens.Space6);
        Root = new Grid { MinHeight = minHeight };
        Root.Children.Add(stack);
        AutomationProperties.SetAutomationId(Root, Id);
        AutomationProperties.SetName(Root, title);
    }

    public Grid Root { get; }

    public ProgressRing Ring { get; }

    public TextBlock Title { get; }

    public TextBlock Status { get; }

    public Border Hint { get; }

    public void SetStatus(string text)
    {
        Status.Text = text;
        Ui.Show(Status, text.Length > 0);
    }

    /// <summary>Shows the calm hint under the status, or hides it with null.</summary>
    public void SetHint(string? text)
    {
        _hintText.Text = text ?? string.Empty;
        AutomationProperties.SetName(Hint, text ?? string.Empty);
        Ui.Show(Hint, text is { Length: > 0 });
    }
}

/// <summary>A row of buttons that wraps onto further lines when it does not fit.</summary>
internal static class FlowButtons
{
    public static UIElement Build(params UIElement?[] items) => Build(Tokens.Space2, items);

    public static UIElement Build(double spacing, params UIElement?[] items)
    {
        UIElement[] children = [.. items.OfType<UIElement>()];
        var host = new StackPanel { Spacing = spacing };
        double lastWidth = -1;
        void Flow(double width)
        {
            lastWidth = width;
            foreach (UIElement child in children)
            {
                if (child is FrameworkElement { Parent: StackPanel row })
                {
                    row.Children.Remove(child);
                }
            }

            host.Children.Clear();
            StackPanel? current = null;
            double used = 0;
            foreach (UIElement child in children)
            {
                child.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
                double need = child.DesiredSize.Width;
                if (current is null || (used > 0 && used + spacing + need > width))
                {
                    current = Ui.H(spacing);
                    host.Children.Add(current);
                    used = 0;
                }

                current.Children.Add(child);
                used += (used > 0 ? spacing : 0) + need;
            }
        }

        Flow(double.PositiveInfinity);
        host.SizeChanged += (_, e) =>
        {
            if (Math.Abs(e.NewSize.Width - lastWidth) > 1 && e.NewSize.Width > 0)
            {
                Flow(e.NewSize.Width);
            }
        };
        return host;
    }
}

/// <summary>The frame of a dialog sheet: title and subtitle, a scrolling body, and a footer with a message and buttons.</summary>
internal sealed class SheetFrame
{
    public SheetFrame(double width)
    {
        Heading = Ui.Text(string.Empty, "DsSubtitle");
        AutomationProperties.SetHeadingLevel(Heading, AutomationHeadingLevel.Level1);
        Subheading = Ui.Secondary(string.Empty);
        Body = new StackPanel { Spacing = Tokens.Space4 };
        Footer = Ui.Secondary(string.Empty);
        Buttons = Ui.H(Tokens.Space2);
        Root = new Grid { Width = width };
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var header = new Border { Padding = new Thickness(Tokens.Space6, Tokens.Space6, Tokens.Space6, Tokens.Space3), Child = Ui.V(Tokens.Space1, Heading, Subheading) };
        Root.Children.Add(header);
        var scroll = new ScrollViewer
        {
            Content = new Border { Padding = new Thickness(Tokens.Space6, Tokens.Space1, Tokens.Space6, Tokens.Space4), Child = Body },
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        Grid.SetRow(scroll, 1);
        Root.Children.Add(scroll);
        var bar = new Border { Style = Ui.Style("DsFooterBar"), Child = Ui.Row(Footer, Buttons) };
        Grid.SetRow(bar, 2);
        Root.Children.Add(bar);
    }

    public Grid Root { get; }

    public TextBlock Heading { get; }

    public TextBlock Subheading { get; }

    public StackPanel Body { get; }

    public TextBlock Footer { get; }

    public StackPanel Buttons { get; }
}
