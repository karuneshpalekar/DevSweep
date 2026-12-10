using DevSweep.App.Toolkit;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace DevSweep.App.Design;

/// <summary>
/// One row of the sidebar (the Mac's <c>mainRow</c> and <c>subRow</c>): an icon (main rows only), a title and a right-aligned badge, with
/// hover and pressed fills that ease, keyboard focus, Enter or Space to open, and Up or Down to move through the list.
/// <see cref="Selected"/> switches the text to the selected colours; <see cref="Filled"/> paints the row's own selected fill (the accent on
/// a main row, a quiet grey on a sub-row). The fill sits on the row itself once the sliding highlight has landed, so text and fill are
/// always measured together (the contrast check walks up the tree).
/// </summary>
internal sealed class SidebarRow
{
    public const double RowHeight = 32;
    public const double SubRowHeight = 26;

    private readonly ContentControl _root;
    private readonly Border _surface;
    private readonly FontIcon? _icon;
    private readonly TextBlock _title;
    private readonly TextBlock _badge;
    private readonly bool _main;
    private readonly Action _activate;
    private readonly Action<SidebarRow, int> _move;
    private bool _hover;
    private bool _pressed;
    private bool _selected;
    private bool _filled;

    public SidebarRow(string key, string title, string? glyph, bool main, Action activate, Action<SidebarRow, int> move)
    {
        Key = key;
        Title = title;
        _main = main;
        _activate = activate;
        _move = move;
        var grid = new Grid { ColumnSpacing = main ? 10 : Tokens.Space2 };
        int column = 0;
        if (glyph is not null)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _icon = new FontIcon { Glyph = glyph, FontSize = 16, Width = 18, VerticalAlignment = VerticalAlignment.Center };
            grid.Children.Add(_icon);
            column = 1;
        }

        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _title = new TextBlock { Text = title, MaxLines = 1, TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        _badge = new TextBlock { MaxLines = 1, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
        Grid.SetColumn(_title, column);
        Grid.SetColumn(_badge, column + 1);
        grid.Children.Add(_title);
        grid.Children.Add(_badge);
        _surface = new Border { Child = grid };
        Motion.SmoothFill(_surface);
        _root = new ContentControl
        {
            Content = _surface,
            Height = main ? RowHeight : SubRowHeight,
            IsTabStop = true,
            UseSystemFocusVisuals = true,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(6),
        };
        AutomationProperties.SetName(_root, title);
        _root.PointerEntered += (_, _) =>
        {
            _hover = true;
            Refresh();
        };
        _root.PointerExited += (_, _) =>
        {
            _hover = false;
            _pressed = false;
            Refresh();
        };
        _root.PointerPressed += (_, _) =>
        {
            _pressed = true;
            Refresh();
        };
        _root.PointerReleased += (_, _) =>
        {
            _pressed = false;
            Refresh();
        };
        _root.PointerCaptureLost += (_, _) =>
        {
            _pressed = false;
            Refresh();
        };
        _root.Tapped += (_, _) => _activate();
        _root.KeyDown += OnKeyDown;
        Refresh();
    }

    /// <summary>The place id (main rows) or the sub-row tag ("health:Ports").</summary>
    public string Key { get; }

    public string Title { get; }

    public FrameworkElement Root => _root;

    /// <summary>The number or size at the end of the row; empty hides it.</summary>
    public string Badge
    {
        get => _badge.Text;
        set
        {
            if (_badge.Text == value)
            {
                return;
            }

            _badge.Text = value;
            Ui.Show(_badge, value.Length > 0);
            AutomationProperties.SetHelpText(_root, value);
        }
    }

    /// <summary>The row is the current one: selected text colours, and selected for UI Automation.</summary>
    public bool Selected
    {
        get => _selected;
        set
        {
            if (_selected != value)
            {
                _selected = value;
                Refresh();
            }
        }
    }

    /// <summary>The row paints its own selected fill (the highlight has landed on it).</summary>
    public bool Filled
    {
        get => _filled;
        set
        {
            if (_filled != value)
            {
                _filled = value;
                Refresh();
            }
        }
    }

    /// <summary>Opens what the row stands for, exactly as a click does.</summary>
    public void Activate() => _activate();

    public bool Focus() => _root.Focus(FocusState.Keyboard);

    /// <summary>For tests: the surface style the row shows right now.</summary>
    public string State => _surface.Style is null ? "none" : _filled ? "selected" : _pressed ? "pressed" : _hover ? "hover" : "rest";

    private void Refresh()
    {
        string level = _main ? "DsNavRow" : "DsNavSubRow";
        string surface = _filled ? level + "Selected"
            : _selected ? level
            : _pressed ? level + "Pressed"
            : _hover ? level + "Hover"
            : level;
        _surface.Style = Ui.Style(surface);
        _title.Style = Ui.Style(_main ? (_selected ? "DsNavTitleSelected" : "DsNavTitle") : (_selected ? "DsNavSubTitleSelected" : "DsNavSubTitle"));
        _badge.Style = Ui.Style(_main && _selected ? "DsNavBadgeSelected" : "DsNavBadge");
        if (_icon is not null)
        {
            _icon.Style = Ui.Style(_selected ? "DsNavIconSelected" : "DsNavIcon");
        }

        AutomationProperties.SetItemStatus(_root, _selected ? "Selected" : string.Empty);
    }

    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, _root))
        {
            return;
        }

        switch (e.Key)
        {
            case VirtualKey.Enter or VirtualKey.Space:
                _activate();
                e.Handled = true;
                break;
            case VirtualKey.Up:
                _move(this, -1);
                e.Handled = true;
                break;
            case VirtualKey.Down:
                _move(this, 1);
                e.Handled = true;
                break;
        }
    }
}
