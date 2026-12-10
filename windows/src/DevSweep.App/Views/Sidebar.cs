using System.ComponentModel;
using DevSweep.App.Design;
using DevSweep.App.Toolkit;
using DevSweep.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Point = Windows.Foundation.Point;
using Rect = Windows.Foundation.Rect;

namespace DevSweep.App.Views;

/// <summary>
/// DevSweep's own sidebar, the Mac's <c>SidebarView</c>: the free-space card, one list of places (Home, Clean up, Projects, Health, History,
/// Settings: those that are on), the open section's sub-rows directly under it, then the update card, "Needs your attention" and the status
/// line, all in one column that scrolls on a short window. The selected row is a rounded accent fill with white text whose highlight slides
/// to the next row (spring); moving to another section first closes the old section's rows, then slides, then opens the new ones. The
/// selection always follows <see cref="MainViewModel.Current"/> (a click, a toast, the tray, a deep link).
/// </summary>
internal sealed class Sidebar
{
    public const double PaneWidth = 250;

    /// <summary>Below this window width the sidebar starts hidden and opens over the page.</summary>
    public const double NarrowBelow = 800;

    private const double RowGap = 2;

    private readonly MainViewModel _model;
    private readonly ScrollViewer _scroll;
    private readonly Grid _column = new();
    private readonly Grid _list = new();
    private readonly StackPanel _rowsPanel = new() { Spacing = RowGap };
    private readonly Border _highlight;
    private readonly TranslateTransform _highlightMove = new();
    private readonly Dictionary<string, SidebarRow> _rows = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SubGroup> _groups = new(StringComparer.Ordinal);
    private string _shown;
    private string _target;
    private int _move;
    private MotionHandle? _slide;

    public Sidebar(MainViewModel model, Subscriptions subs)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(subs);
        _model = model;
        _shown = model.Current;
        _target = model.Current;

        _highlight = new Border
        {
            Style = Ui.Style("DsNavHighlight"),
            Height = SidebarRow.RowHeight,
            VerticalAlignment = VerticalAlignment.Top,
            Opacity = 0,
            IsHitTestVisible = false,
            RenderTransform = _highlightMove,
        };
        _list.Children.Add(_highlight);
        _list.Children.Add(_rowsPanel);
        _list.Margin = new Thickness(10, 2, 10, Tokens.Space3);
        _rowsPanel.TabFocusNavigation = KeyboardNavigationMode.Once;
        AutomationProperties.SetName(_rowsPanel, "DevSweep places");
        foreach (Place place in model.Places)
        {
            string id = place.Id;
            var row = new SidebarRow(id, place.Title, Icons.ForPlace(id, place.Glyph), main: true, () => Pick(id), MoveFocus);
            _rows[id] = row;
            _rowsPanel.Children.Add(row.Root);
            if (SidebarSubRows.Has(id))
            {
                var group = new SubGroup(this, id);
                _groups[id] = group;
                _rowsPanel.Children.Add(group.Root);
            }
        }

        var header = (FrameworkElement)SidebarView.Header(model.Sidebar, subs);
        StackPanel footer = SidebarView.Footer(model, subs, UpdateCard.Build(model.Background.Updates, subs));
        footer.Margin = new Thickness(0, Tokens.Space2, 0, 0);
        _column.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _column.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _column.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _column.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(_list, 1);
        Grid.SetRow(footer, 3);
        _column.Children.Add(header);
        _column.Children.Add(_list);
        _column.Children.Add(footer);
        _scroll = new ScrollViewer
        {
            Content = _column,
            Width = PaneWidth,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollMode = ScrollMode.Disabled,
        };
        AutomationProperties.SetName(_scroll, "Sidebar");
        // The footer sits at the bottom when there is room (as on the Mac) and scrolls with everything else when there is not.
        _scroll.SizeChanged += (_, _) => _column.MinHeight = _scroll.ActualHeight;

        subs.On(model.Sidebar, null, UpdateBadges);
        foreach (string id in _groups.Keys)
        {
            INotifyPropertyChanged source = id switch
            {
                "cleanup" => model.CleanUp,
                "projects" => model.Projects,
                _ => model.Health,
            };
            subs.On(source, null, RefreshGroups);
        }

        if (_groups.Count > 0)
        {
            subs.OnCollection(model.CleanUp.Filters, RefreshGroups);
            subs.On(model.Scan, nameof(ScanViewModel.HasScanned), RefreshGroups);
        }

        if (_rows.TryGetValue(_shown, out SidebarRow? first))
        {
            first.Selected = true;
            first.Filled = true;
        }

        if (_groups.TryGetValue(_shown, out SubGroup? open))
        {
            open.SetOpen(true, animate: false);
        }

        subs.On(model, nameof(MainViewModel.Current), Follow);
    }

    /// <summary>The whole column; the window puts it beside the page (or over it on a narrow window).</summary>
    public FrameworkElement Root => _scroll;

    /// <summary>Runs after a row was picked with the mouse or keyboard (the window closes the overlay then).</summary>
    public Action? Picked { get; set; }

    /// <summary>Logs each move (smoke test).</summary>
    public bool Trace { get; set; }

    public bool IsEnabled
    {
        get => _scroll.IsEnabled;
        set => _scroll.IsEnabled = value;
    }

    /// <summary>The places that have a row.</summary>
    public IReadOnlyCollection<string> RowIds => [.. _rows.Keys];

    /// <summary>The place the sidebar is on (or moving to).</summary>
    public string Target => _target;

    /// <summary>A place's row, or a sub-row by its tag ("health:Ports"); null when there is none.</summary>
    public FrameworkElement? Row(string key)
    {
        if (_rows.TryGetValue(key, out SidebarRow? row))
        {
            return row.Root;
        }

        foreach (SubGroup group in _groups.Values)
        {
            if (group.Rows.FirstOrDefault(r => r.Key == key) is { } sub)
            {
                return sub.Root;
            }
        }

        return null;
    }

    /// <summary>True when this place is the selected row (the highlight is on it, or sliding to it).</summary>
    public bool IsSelected(string id) => _target == id && _rows.ContainsKey(id);

    /// <summary>The one row that paints the accent fill right now; null when none or more than one does.</summary>
    public string? HighlightedPlace
    {
        get
        {
            string[] filled = [.. _rows.Where(r => r.Value.Filled).Select(r => r.Key)];
            return filled.Length == 1 ? filled[0] : null;
        }
    }

    /// <summary>The sub-row with the quiet fill in a section; null when none.</summary>
    public string? HighlightedSubRow(string placeId)
        => _groups.TryGetValue(placeId, out SubGroup? group) ? group.Rows.FirstOrDefault(r => r.Filled)?.Key : null;

    /// <summary>The sub-rows shown under a section right now (only the open section has any).</summary>
    public IReadOnlyList<string> SubRowTags(string placeId)
        => _groups.TryGetValue(placeId, out SubGroup? group) ? group.Tags : [];

    public string Describe()
        => $"on '{_shown}', moving to '{_target}', accent row '{HighlightedPlace ?? "none"}', open: [{string.Join(", ", _groups.Values.Where(g => g.IsShowing).Select(g => g.Place))}], column {_column.ActualHeight:0} px in a viewer {_scroll.ActualHeight:0} px high";

    /// <summary>Opens a place exactly as a click on its row does.</summary>
    public void Click(string id)
    {
        if (!_rows.TryGetValue(id, out SidebarRow? row))
        {
            throw new InvalidOperationException($"There is no sidebar row for '{id}'.");
        }

        row.Activate();
    }

    private void Pick(string id)
    {
        _model.Go(id);
        Picked?.Invoke();
    }

    private void PickSub(string tag)
    {
        _model.Go(SidebarSubRows.Open(_model, tag));
        Picked?.Invoke();
    }

    private void UpdateBadges()
    {
        foreach ((string id, SidebarRow row) in _rows)
        {
            row.Badge = _model.Sidebar.CountFor(id);
        }
    }

    private void RefreshGroups()
    {
        foreach (SubGroup group in _groups.Values)
        {
            group.Update(SidebarSubRows.For(_model, group.Place));
        }
    }

    /// <summary>The Mac's <c>go(to:)</c>: close the open section's rows, then slide the highlight, then open the new section's rows.</summary>
    private void Follow()
    {
        string target = _model.Current;
        if (!_rows.ContainsKey(target) || target == _target)
        {
            RefreshGroups();
            return;
        }

        if (Trace)
        {
            Log.Write($"sidebar: follow '{target}' ({Describe()})");
        }

        _target = target;
        int move = ++_move;
        _slide?.Cancel();
        bool animate = Motion.Enabled && _scroll.ActualHeight > 0;
        SubGroup? closing = null;
        foreach (SubGroup group in _groups.Values)
        {
            if (group.Place == target)
            {
                continue;
            }

            if (animate && closing is null && group.IsShowing)
            {
                closing = group;
            }
            else
            {
                group.SetOpen(false, animate: false);
            }
        }

        if (closing is null)
        {
            Slide(target, move, animate);
            return;
        }

        closing.SetOpen(false, animate: true, () =>
        {
            if (move == _move)
            {
                Slide(target, move, animate: true);
            }
        });
    }

    private void Slide(string target, int move, bool animate)
    {
        string from = _shown;
        _shown = target;
        foreach ((string id, SidebarRow row) in _rows)
        {
            row.Filled = false;
            row.Selected = id == target;
        }

        SidebarRow to = _rows[target];
        _list.UpdateLayout();
        bool laidOut = to.Root.ActualHeight > 0 && _rows[from].Root.ActualHeight > 0;
        double end = laidOut ? Y(to.Root) : 0;
        double start = _highlight.Opacity > 0 ? _highlightMove.Y : laidOut ? Y(_rows[from].Root) : 0;
        if (_groups.TryGetValue(target, out SubGroup? group))
        {
            group.SetOpen(true, animate);
        }

        void Land()
        {
            if (move != _move)
            {
                return;
            }

            _highlightMove.Y = end;
            _highlight.Opacity = 0;
            to.Filled = true;
        }

        if (!animate || !laidOut || from == target)
        {
            Land();
            return;
        }

        _highlightMove.Y = start;
        _highlight.Opacity = 1;
        _slide = Motion.Run(Motion.SlideMs, Ease.Spring, t => _highlightMove.Y = Motion.Lerp(start, end, t), Land);
    }

    private double Y(FrameworkElement row) => row.TransformToVisual(_list).TransformPoint(new Point(0, 0)).Y;

    /// <summary>Up and Down move through the rows on screen, sub-rows included, in the order they are shown.</summary>
    private void MoveFocus(SidebarRow row, int delta)
    {
        var order = new List<SidebarRow>();
        foreach (Place place in _model.Places)
        {
            if (_rows.TryGetValue(place.Id, out SidebarRow? main))
            {
                order.Add(main);
            }

            if (_groups.TryGetValue(place.Id, out SubGroup? group) && group.IsShowing)
            {
                order.AddRange(group.Rows);
            }
        }

        int index = order.IndexOf(row);
        if (index < 0)
        {
            return;
        }

        order[Math.Clamp(index + delta, 0, order.Count - 1)].Focus();
    }

    /// <summary>The rows under one section, with their own quiet highlight that slides between them.</summary>
    private sealed class SubGroup
    {
        private const double Gap = 1;

        private readonly Sidebar _owner;
        private readonly StackPanel _panel = new() { Spacing = Gap };
        private readonly Border _highlight;
        private readonly TranslateTransform _move = new();
        private readonly List<SidebarRow> _rows = [];
        private string[] _tags = [];
        private string? _selected;
        private bool _wanted;
        private MotionHandle? _motion;
        private MotionHandle? _slide;

        public SubGroup(Sidebar owner, string place)
        {
            _owner = owner;
            Place = place;
            Root = new Grid { Margin = new Thickness(12, 0, 0, 3), Visibility = Visibility.Collapsed };
            _highlight = new Border
            {
                Style = Ui.Style("DsNavSubHighlight"),
                Height = SidebarRow.SubRowHeight,
                VerticalAlignment = VerticalAlignment.Top,
                Opacity = 0,
                IsHitTestVisible = false,
                RenderTransform = _move,
            };
            Root.Children.Add(_highlight);
            Root.Children.Add(_panel);
            AutomationProperties.SetName(_panel, place);
        }

        public string Place { get; }

        public Grid Root { get; }

        public bool IsShowing => Root.Visibility == Visibility.Visible;

        public List<SidebarRow> Rows => _rows;

        public IReadOnlyList<string> Tags => _wanted && IsShowing ? [.. _tags] : [];

        public void Update(IReadOnlyList<SubRow> list)
        {
            if (!list.Select(r => r.Tag).SequenceEqual(_tags))
            {
                _slide?.Cancel();
                _highlight.Opacity = 0;
                _panel.Children.Clear();
                _rows.Clear();
                _tags = [.. list.Select(r => r.Tag)];
                foreach (SubRow item in list)
                {
                    string tag = item.Tag;
                    var row = new SidebarRow(tag, item.Title, null, main: false, () => _owner.PickSub(tag), _owner.MoveFocus);
                    _rows.Add(row);
                    _panel.Children.Add(row.Root);
                }

                _selected = null;
            }

            string? selected = null;
            for (int i = 0; i < list.Count; i++)
            {
                _rows[i].Badge = list[i].Count;
                if (list[i].Selected)
                {
                    selected = list[i].Tag;
                }
            }

            if (selected != _selected)
            {
                Select(selected);
            }

            bool show = _wanted && _rows.Count > 0;
            if (_motion is null && show != IsShowing)
            {
                Root.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                if (show)
                {
                    Motion.FadeIn(Root);
                }
            }
        }

        private void Select(string? selected)
        {
            string? from = _selected;
            _selected = selected;
            SidebarRow? to = _rows.FirstOrDefault(r => r.Key == selected);
            SidebarRow? old = _rows.FirstOrDefault(r => r.Key == from);
            foreach (SidebarRow row in _rows)
            {
                row.Filled = false;
                row.Selected = row.Key == selected;
            }

            _slide?.Cancel();
            _slide = null;
            if (to is null)
            {
                _highlight.Opacity = 0;
                return;
            }

            bool animate = Motion.Enabled && IsShowing && _motion is null && old is not null && old.Root.ActualHeight > 0 && to.Root.ActualHeight > 0;
            if (!animate)
            {
                _highlight.Opacity = 0;
                to.Filled = true;
                return;
            }

            double start = _highlight.Opacity > 0 ? _move.Y : Y(old!.Root);
            double end = Y(to.Root);
            _move.Y = start;
            _highlight.Opacity = 1;
            _slide = Motion.Run(Motion.SlideMs, Ease.Spring, t => _move.Y = Motion.Lerp(start, end, t), () =>
            {
                _slide = null;
                _move.Y = end;
                _highlight.Opacity = 0;
                to.Filled = true;
            });
        }

        private double Y(FrameworkElement row) => row.TransformToVisual(Root).TransformPoint(new Point(0, 0)).Y;

        private double Natural() => _rows.Count == 0 ? 0 : (_rows.Count * SidebarRow.SubRowHeight) + ((_rows.Count - 1) * Gap);

        /// <summary>Opens or closes the rows: height and opacity over <see cref="Motion.SwapMs"/>, or at once.</summary>
        public void SetOpen(bool open, bool animate, Action? done = null)
        {
            _wanted = open;
            _motion?.Cancel();
            _motion = null;
            bool show = open && _rows.Count > 0;
            if (!animate || !Motion.Enabled)
            {
                Settle(show);
                done?.Invoke();
                return;
            }

            if (show)
            {
                double from = IsShowing ? Root.ActualHeight : 0;
                double to = Natural();
                Root.Visibility = Visibility.Visible;
                _motion = Motion.Run(Motion.SwapMs, Ease.InOut, t => Apply(Motion.Lerp(from, to, t), t), () =>
                {
                    _motion = null;
                    Settle(true);
                    done?.Invoke();
                });
            }
            else if (IsShowing)
            {
                double from = Root.ActualHeight > 0 ? Root.ActualHeight : Natural();
                double fromOpacity = Root.Opacity;
                _motion = Motion.Run(Motion.SwapMs, Ease.InOut, t => Apply(Motion.Lerp(from, 0, t), Motion.Lerp(fromOpacity, 0, t)), () =>
                {
                    _motion = null;
                    Settle(false);
                    done?.Invoke();
                });
            }
            else
            {
                Settle(false);
                done?.Invoke();
            }
        }

        private void Apply(double height, double opacity)
        {
            height = Math.Max(0, height);
            Root.Height = height;
            Root.Opacity = opacity;
            Root.Clip = new RectangleGeometry { Rect = new Rect(0, 0, PaneWidth, height) };
        }

        private void Settle(bool show)
        {
            Root.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            Root.Height = double.NaN;
            Root.Opacity = 1;
            Root.Clip = null;
        }
    }
}
