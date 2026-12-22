using DevSweep.App.Design;
using DevSweep.App.Toolkit;
using DevSweep.App.ViewModels;
using DevSweep.App.ViewModels.Settings;
using DevSweep.App.Views;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics;
using Windows.Graphics.Imaging;
using Windows.UI;
using Rect = Windows.Foundation.Rect;
using Windows.Storage.Streams;

namespace DevSweep.App;

/// <summary>
/// The one window: Mica backdrop, content in the title bar (the sidebar toggle, the logo, the theme button), DevSweep's own
/// <see cref="Sidebar"/> with the places Core's modules provide beside the page (over it on a narrow window), and a sheet layer
/// (Welcome, Review) inside the window so keyboard focus stays in it and screenshots capture it.
/// </summary>
internal sealed partial class MainWindow : Window
{
    private readonly MainViewModel _model;
    private readonly Grid _root = new();
    private readonly Grid _body = new();
    private readonly ColumnDefinition _sidebarColumn = new() { Width = new GridLength(Sidebar.PaneWidth) };
    private readonly Border _sidebarHost = new();
    private readonly Grid _sidebarScrim = new() { Visibility = Visibility.Collapsed, Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
    private readonly Border _pageFrame = new();
    private readonly Border _page = new() { RenderTransform = new TranslateTransform() };
    private Sidebar _sidebar = null!;
    private Button _sidebarButton = new();
    private bool _sidebarWanted = true;
    private bool _narrow;
    private bool _overlayOpen;
    private readonly Grid _sheetLayer = new() { Visibility = Visibility.Collapsed };
    private readonly Border _sheet = new() { MaxWidth = 720, Margin = new Thickness(24), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Subscriptions _windowSubs = new();
    private Subscriptions _pageSubs = new();
    private Subscriptions _sheetSubs = new();
    private string? _sheetKind;
    private string? _shownPage;
    private MotionHandle? _pageMotion;
    private MotionHandle? _sheetMotion;
    private bool _allowClose;
    private Button _themeButton = new();
    private FontIcon _themeIcon = new();
    private TextBlock _themeText = new();
    private readonly ColumnDefinition _captionInset = new() { Width = new GridLength(138) };
    private BitmapImage? _logo;
    private bool _logoFailed;
    private (int Width, int Height) _minimumSize = (WindowSizing.MinimumWidth, WindowSizing.MinimumHeight);

    private readonly bool _screenshots;

    public MainWindow(MainViewModel model, bool screenshots)
    {
        _model = model;
        _screenshots = screenshots;
        Title = "DevSweep";
        ExtendsContentIntoTitleBar = true;
        if (!screenshots)
        {
            SystemBackdrop = new MicaBackdrop();
        }
        else
        {
            // Mica is not part of a RenderTargetBitmap; screenshots use the solid base colour.
            _root.Style = Ui.Style("DsRoot");
        }

        SizeWindow(screenshots);
        ApplyWindowIcon();
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;

        _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Tokens.TitleBarHeight) });
        _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid titleBar = BuildTitleBar();
        _root.Children.Add(titleBar);
        BuildBody();
        Grid.SetRow(_body, 1);
        _root.Children.Add(_body);

        var scrim = new Grid { Style = Ui.Style("DsScrim") };
        _sheet.Style = Ui.Style("DsSheet");
        _sheetLayer.Children.Add(scrim);
        _sheetLayer.Children.Add(_sheet);
        Grid.SetRowSpan(_sheetLayer, 2);
        _root.Children.Add(_sheetLayer);
        _root.KeyDown += OnKeyDown;
        Content = _root;
        SetTitleBar(titleBar);

        AppWindow.Closing += OnAppWindowClosing;
        _windowSubs.On(model, nameof(MainViewModel.Current), ShowPage);
        _windowSubs.On(model, nameof(MainViewModel.ShowWelcome), UpdateSheet);
        _windowSubs.On(model.Review, nameof(ReviewViewModel.Stage), UpdateSheet);
        _windowSubs.On(model.Projects, nameof(ProjectsViewModel.Sheet), UpdateSheet);
        _windowSubs.On(model.SettingsPage, nameof(SettingsViewModel.Appearance), ApplyTheme);
        _root.ActualThemeChanged += (_, _) => ApplyCaptionColors();
        _root.Loaded += (_, _) =>
        {
            UpdateCaptionInset();
            UpdateTitleBarRegions();
        };
        _root.SizeChanged += (_, _) =>
        {
            UpdateCaptionInset();
            DispatcherQueue.TryEnqueue(UpdateTitleBarRegions);
        };
        _themeButton.SizeChanged += (_, _) => UpdateTitleBarRegions();
        Closed += (_, _) =>
        {
            _windowSubs.Dispose();
            _pageSubs.Dispose();
            _sheetSubs.Dispose();
        };
    }

    public FrameworkElement Root => _root;

    /// <summary>True while the window is on screen (not hidden in the tray, not minimised); live lists pause when it is not.</summary>
    public bool IsShowing => AppWindow.IsVisible && AppWindow.Presenter is not OverlappedPresenter { State: OverlappedPresenterState.Minimized };

    /// <summary>The page's side panel while it is on screen (Clean up); null otherwise. Tests drive it.</summary>
    public SidePanel? ActivePanel { get; set; }

    /// <summary>
    /// When this returns true, closing the window only hides it (DevSweep stays in the tray, so scheduled scans
    /// and alerts keep running). The app sets it from the "open at login" switch; null (screenshots, smoke) closes normally.
    /// </summary>
    public Func<bool>? KeepInTray { get; set; }

    /// <summary>Lets the next close really close the window (Quit from the tray).</summary>
    public void AllowClose() => _allowClose = true;

    /// <summary>Shows the window again (from the tray, a toast, or a second start), restoring it if it was minimised.</summary>
    public void RevealWindow()
    {
        AppWindow.Show();
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
        {
            presenter.Restore();
        }

        Activate();
    }

    private void OnAppWindowClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (!_allowClose && KeepInTray?.Invoke() == true)
        {
            args.Cancel = true;
            sender.Hide();
        }
    }

    public MainViewModel Model => _model;

    /// <summary>Forces a theme (screenshots); null follows Settings.</summary>
    public void SetTheme(ElementTheme theme)
    {
        _root.RequestedTheme = theme;
        ApplyCaptionColors();
    }

    /// <summary>
    /// Follows Settings: the content, the title bar (it is part of the content), the Mica backdrop (it follows the
    /// content's theme) and the system caption buttons (which would otherwise follow Windows, not DevSweep) all switch live.
    /// </summary>
    public void ApplyTheme()
    {
        AppearanceMode mode = _model.SettingsPage.Appearance;
        _root.RequestedTheme = mode switch
        {
            AppearanceMode.Light => ElementTheme.Light,
            AppearanceMode.Dark => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };
        _themeIcon.Glyph = mode switch
        {
            AppearanceMode.Light => Icons.Sun,
            AppearanceMode.Dark => Icons.Moon,
            _ => Icons.Auto,
        };
        _themeText.Text = SettingsViewModel.AppearanceName(mode);
        string label = _model.SettingsPage.ThemeButtonLabel;
        AutomationProperties.SetName(_themeButton, label);
        Ui.Tip(_themeButton, label);
        ApplyCaptionColors();
    }

    /// <summary>The colour the system caption buttons (minimise, maximise, close) were last given; null where the platform cannot recolour them.</summary>
    public Color? CaptionForeground { get; private set; }

    private void ApplyCaptionColors()
    {
        if (!AppWindowTitleBar.IsCustomizationSupported())
        {
            return;
        }

        bool dark = _root.ActualTheme == ElementTheme.Dark;
        Color foreground = dark ? Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0xFF, 0x1B, 0x1B, 0x1B);
        Color inactive = Color.FromArgb(0xFF, 0x8A, 0x8A, 0x8A);
        Color none = Color.FromArgb(0, 0, 0, 0);
        AppWindowTitleBar bar = AppWindow.TitleBar;
        bar.ButtonBackgroundColor = none;
        bar.ButtonInactiveBackgroundColor = none;
        bar.ButtonForegroundColor = foreground;
        bar.ButtonInactiveForegroundColor = inactive;
        bar.ButtonHoverBackgroundColor = dark ? Color.FromArgb(0x19, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x0F, 0, 0, 0);
        bar.ButtonHoverForegroundColor = foreground;
        bar.ButtonPressedBackgroundColor = dark ? Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x1E, 0, 0, 0);
        bar.ButtonPressedForegroundColor = foreground;
        CaptionForeground = foreground;
    }

    /// <summary>What the theme is right now, for the smoke log: the asked-for and the actual element theme and the caption button colour.</summary>
    public string DescribeTheme()
        => $"setting={_model.SettingsPage.Appearance}, requested={_root.RequestedTheme}, actual={_root.ActualTheme}, caption buttons={(CaptionForeground is { } c ? $"#{c.R:X2}{c.G:X2}{c.B:X2}" : "system")}, button \"{_themeText.Text}\" / {AutomationProperties.GetName(_themeButton)}";

    /// <summary>The theme the content is really showing (Light or Dark).</summary>
    public ElementTheme ActualTheme => _root.ActualTheme;

    /// <summary>The first control of type <typeparamref name="T"/> in the window with this automation name (tests).</summary>
    public T? Find<T>(string automationName)
        where T : DependencyObject
        => Find<T>(_root, automationName);

    private static T? Find<T>(DependencyObject parent, string automationName)
        where T : DependencyObject
    {
        int count = VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < count; i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match && AutomationProperties.GetName(child) == automationName)
            {
                return match;
            }

            if (Find<T>(child, automationName) is { } deeper)
            {
                return deeper;
            }
        }

        return default;
    }


    /// <summary>True when the sidebar shows this place as the selected row.</summary>
    public bool IsSelected(string id) => _sidebar.IsSelected(id);

    /// <summary>What the sidebar has selected, for failure messages.</summary>
    public string DescribeSelection() => _sidebar.Describe();

    /// <summary>Clicks the title bar's theme button the way UI Automation does (smoke test); returns false when it cannot be invoked.</summary>
    public bool ClickThemeButton()
    {
        if (!_themeButton.IsEnabled)
        {
            return false;
        }

        new Microsoft.UI.Xaml.Automation.Peers.ButtonAutomationPeer(_themeButton).Invoke();
        return true;
    }

    /// <summary>Clicks the title bar's sidebar button the way UI Automation does (tests).</summary>
    public void ClickSidebarButton() => new Microsoft.UI.Xaml.Automation.Peers.ButtonAutomationPeer(_sidebarButton).Invoke();

    /// <summary>Waits until layout has run and two frames have been drawn.</summary>
    public async Task WaitForRenderAsync(int extraMilliseconds = 150)
    {
        _root.UpdateLayout();
        for (int i = 0; i < 2; i++)
        {
            var frame = new TaskCompletionSource();
            void OnRendering(object? sender, object e)
            {
                CompositionTarget.Rendering -= OnRendering;
                frame.TrySetResult();
            }

            CompositionTarget.Rendering += OnRendering;
            await Task.WhenAny(frame.Task, Task.Delay(2000));
        }

        await Task.Delay(extraMilliseconds);
    }

    /// <summary>Saves the window's own content as a PNG (RenderTargetBitmap: only this window, never the screen).</summary>
    public async Task<(int Width, int Height)> CaptureAsync(string path)
    {
        (int width, int height, _, _) = await CaptureWithBrightnessAsync(path);
        return (width, height);
    }

    /// <summary>
    /// Like <see cref="CaptureAsync"/>, and also the average brightness (0 to 255) of the title bar strip and of the content
    /// below it, so a test can tell a light shot from a dark one without looking at it.
    /// </summary>
    public async Task<(int Width, int Height, double TitleBar, double Content)> CaptureWithBrightnessAsync(string path)
    {
        var bitmap = new RenderTargetBitmap();
        await bitmap.RenderAsync(_root);
        IBuffer pixels = await bitmap.GetPixelsAsync();
        (double titleBrightness, double contentBrightness) = Brightness(System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions.ToArray(pixels), bitmap.PixelWidth, bitmap.PixelHeight, (int)Math.Round(Tokens.TitleBarHeight * (_root.XamlRoot?.RasterizationScale ?? 1)));
        using var stream = new InMemoryRandomAccessStream();
        BitmapEncoder encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
        double dpi = 96 * (_root.XamlRoot?.RasterizationScale ?? 1);
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, (uint)bitmap.PixelWidth, (uint)bitmap.PixelHeight, dpi, dpi, System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions.ToArray(pixels));
        await encoder.FlushAsync();
        stream.Seek(0);
        byte[] bytes = new byte[stream.Size];
        using (DataReader reader = new(stream.GetInputStreamAt(0)))
        {
            await reader.LoadAsync((uint)stream.Size);
            reader.ReadBytes(bytes);
        }

        await File.WriteAllBytesAsync(path, bytes);
        return (bitmap.PixelWidth, bitmap.PixelHeight, titleBrightness, contentBrightness);
    }

    /// <summary>Mean luma of BGRA pixels, separately for the first <paramref name="titleRows"/> rows and the rest (every 3rd pixel and row is enough).</summary>
    private static (double Title, double Content) Brightness(byte[] bgra, int width, int height, int titleRows)
    {
        double[] sum = new double[2];
        long[] count = new long[2];
        for (int y = 0; y < height; y += 3)
        {
            int part = y < titleRows ? 0 : 1;
            for (int x = 0; x < width; x += 3)
            {
                int i = ((y * width) + x) * 4;
                sum[part] += (0.0722 * bgra[i]) + (0.7152 * bgra[i + 1]) + (0.2126 * bgra[i + 2]);
                count[part]++;
            }
        }

        return (count[0] == 0 ? 0 : sum[0] / count[0], count[1] == 0 ? 0 : sum[1] / count[1]);
    }

    /// <summary>Picks a folder (Settings, project folders).</summary>
    public async Task<string?> PickFolderAsync()
    {
        var picker = new Windows.Storage.Pickers.FolderPicker();
        picker.FileTypeFilter.Add("*");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        Windows.Storage.StorageFolder? folder = await picker.PickSingleFolderAsync();
        return folder?.Path;
    }

    /// <summary>True while a Projects sheet is working (a download, a publish): Esc does not close it then.</summary>
    public bool SheetBusy { get; set; }

    /// <summary>Tells the person something in a dialog with one Close button.</summary>
    public async Task InformAsync(string title, UIElement content)
    {
        var dialog = new ContentDialog
        {
            Title = title,
            Content = content,
            CloseButtonText = "Close",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = _root.XamlRoot,
            RequestedTheme = _root.ActualTheme,
        };
        await dialog.ShowAsync();
    }

    /// <summary>Asks a yes/no question in a dialog.</summary>
    public async Task<bool> ConfirmAsync(string title, string text, string yes)
    {
        var dialog = new ContentDialog
        {
            Title = title,
            Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = yes,
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = _root.XamlRoot,
            RequestedTheme = _root.ActualTheme,
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    /// <summary>Whether the logo in the title bar decoded (smoke test): "loaded", "failed" or "missing".</summary>
    public string LogoState => _logo is null ? "missing" : _logoFailed ? "failed" : _logo.PixelWidth > 0 ? "loaded" : "pending";

    /// <summary>Whether the window has its own big and small icon (they are not the generic system one).</summary>
    public (bool Small, bool Big) WindowIcons
    {
        get
        {
            (nint small, nint big) = Win32Window.GetIcons(WinRT.Interop.WindowNative.GetWindowHandle(this));
            return (small != 0, big != 0);
        }
    }

    private void ApplyWindowIcon()
    {
        if (!AppAssets.HasIcon)
        {
            Log.Write("icon: Assets\\DevSweep.ico is missing next to the exe");
            return;
        }

        try
        {
            AppWindow.SetIcon(AppAssets.IconPath);
        }
        catch (Exception ex) when (ex is ArgumentException or System.Runtime.InteropServices.COMException or IOException)
        {
            Log.Write("icon: AppWindow.SetIcon failed: " + ex.Message);
        }

        // Make sure Alt+Tab, the taskbar and the title bar really have the logo, whatever SetIcon did.
        nint window = WinRT.Interop.WindowNative.GetWindowHandle(this);
        (nint small, nint big) = Win32Window.GetIcons(window);
        if (small == 0 || big == 0)
        {
            Win32Window.SetIcons(window, AppAssets.IconPath);
        }
    }

    /// <summary>
    /// Opens at 1240 x 820 (device-independent) but never bigger than the screen's work area, centred, with a minimum
    /// size (1000 x 680) at which every place in the navigation is still on screen. A window taller than a small screen
    /// pushed the navigation's last item off the bottom.
    /// </summary>
    private void SizeWindow(bool screenshots)
    {
        if (screenshots)
        {
            AppWindow.Resize(new SizeInt32(1280, 840));
        }
        else
        {
            double scale = Win32Window.GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
            RectInt32 work = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
            (PixelRect bounds, int minWidth, int minHeight) = WindowSizing.Fit(new PixelRect(work.X, work.Y, work.Width, work.Height), scale);
            AppWindow.MoveAndResize(new RectInt32(bounds.X, bounds.Y, bounds.Width, bounds.Height));
            _minimumSize = (minWidth, minHeight);
        }

        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = _minimumSize.Width;
            presenter.PreferredMinimumHeight = _minimumSize.Height;
        }
    }

    /// <summary>Resizes to the smallest size the window allows (smoke and screenshot checks of the navigation).</summary>
    public void ResizeToMinimum() => AppWindow.Resize(new SizeInt32(_minimumSize.Width, _minimumSize.Height));

    public void ResizeTo(int width, int height) => AppWindow.Resize(new SizeInt32(width, height));

    /// <summary>Lets the window get narrower than its usual minimum (the tour's check of the sidebar over the page); false restores the minimum.</summary>
    public void AllowSmallWindow(bool allow)
    {
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = allow ? 600 : _minimumSize.Width;
            presenter.PreferredMinimumHeight = allow ? 500 : _minimumSize.Height;
        }
    }

    public SizeInt32 WindowSize => AppWindow.Size;

    private Grid BuildTitleBar()
    {
        var bar = new Grid { Padding = new Thickness(Tokens.Space2, 0, 0, 0), ColumnSpacing = Tokens.Space1 };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.ColumnDefinitions.Add(_captionInset);

        // The Mac's sidebar toggle, left of the app title: hides and shows the sidebar (opens it over the page on a narrow window).
        _sidebarButton = new Button
        {
            Content = Ui.Icon(Icons.SidebarToggle, 14),
            Width = 36,
            Height = 32,
            Padding = new Thickness(0),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        _sidebarButton.Click += (_, _) => SetPaneOpen(!PaneOpen);
        bar.Children.Add(_sidebarButton);

        UIElement logo;
        if (AppAssets.HasLogo)
        {
            _logo = new BitmapImage(new Uri(AppAssets.LogoPath));
            _logo.ImageFailed += (_, _) => _logoFailed = true;
            logo = new Image { Source = _logo, Width = 20, Height = 20, Stretch = Stretch.Uniform };
        }
        else
        {
            logo = Ui.Icon(Icons.Logo, 16);
        }

        AutomationProperties.SetName(logo, "DevSweep logo");
        // "Beta" next to the name, so nobody mistakes this build for a finished product.
        Border beta = Ds.StatusTag("Beta", ViewModels.Text.Tone.Accent);
        AutomationProperties.SetName(beta, "Beta: DevSweep for Windows is still in beta");
        StackPanel title = Ui.H(Tokens.Space3, logo, Ui.Text("DevSweep", "DsCaption"), beta);
        title.VerticalAlignment = VerticalAlignment.Center;
        title.Margin = new Thickness(Tokens.Space1, 0, 0, 0);
        Grid.SetColumn(title, 1);
        bar.Children.Add(title);

        _themeIcon = Ui.Icon(Icons.Auto, 14);
        _themeText = Ui.Caption("System");
        _themeButton = new Button
        {
            Content = Ui.H(Tokens.Space2, _themeIcon, _themeText),
            Height = 32,
            Padding = new Thickness(Tokens.Space3, 0, Tokens.Space3, 0),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        _themeButton.Click += (_, _) => _model.SettingsPage.CycleAppearance();
        Grid.SetColumn(_themeButton, 2);
        bar.Children.Add(_themeButton);
        if (_screenshots)
        {
            // A capture of the window's content has no system caption buttons; draw stand-ins so the shot shows where the theme button really sits.
            StackPanel caption = Ui.H(0, Ui.Icon("\uE921", 10), Ui.Icon("\uE922", 10), Ui.Icon("\uE8BB", 10));
            foreach (UIElement part in caption.Children)
            {
                ((FrameworkElement)part).Width = 46;
            }

            caption.VerticalAlignment = VerticalAlignment.Center;
            caption.HorizontalAlignment = HorizontalAlignment.Right;
            caption.IsHitTestVisible = false;
            Grid.SetColumn(caption, 3);
            bar.Children.Add(caption);
        }

        return bar;
    }

    /// <summary>Keeps the title bar's buttons clear of the system caption buttons on the right.</summary>
    private void UpdateCaptionInset()
    {
        double scale = _root.XamlRoot?.RasterizationScale ?? 1;
        double inset = AppWindow.TitleBar.RightInset / scale;
        _captionInset.Width = new GridLength(inset > 0 ? inset + Tokens.Space1 : 144);
    }

    /// <summary>
    /// The buttons in the title bar take clicks: everything else in it drags the window (SetTitleBar), so their rectangles are marked as
    /// pass-through for the non-client input.
    /// </summary>
    private void UpdateTitleBarRegions()
    {
        if (_root.XamlRoot is null)
        {
            return;
        }

        double scale = _root.XamlRoot.RasterizationScale;
        var rects = new List<RectInt32>();
        foreach (FrameworkElement button in new FrameworkElement[] { _sidebarButton, _themeButton })
        {
            if (button.ActualWidth <= 0 || button.Visibility != Visibility.Visible)
            {
                continue;
            }

            Rect b = button.TransformToVisual(_root).TransformBounds(new Rect(0, 0, button.ActualWidth, button.ActualHeight));
            rects.Add(new RectInt32((int)Math.Round(b.X * scale), (int)Math.Round(b.Y * scale), (int)Math.Round(b.Width * scale), (int)Math.Round(b.Height * scale)));
        }

        try
        {
            Microsoft.UI.Input.InputNonClientPointerSource.GetForWindowId(AppWindow.Id).SetRegionRects(Microsoft.UI.Input.NonClientRegionKind.Passthrough, [.. rects]);
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or ArgumentException or InvalidOperationException)
        {
            Log.Write("title bar: could not mark the buttons as pass-through: " + ex.Message);
        }
    }

    /// <summary>The sidebar beside the page (a fixed column), or over it on a narrow window; the page sits on the layer fill with a rounded corner.</summary>
    private void BuildBody()
    {
        _sidebar = new Sidebar(_model, _windowSubs) { Picked = () => SetOverlay(false) };
        _body.ColumnDefinitions.Add(_sidebarColumn);
        _body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _pageFrame.Style = Ui.Style("DsPageSurface");
        _pageFrame.Child = _page;
        Grid.SetColumn(_pageFrame, 1);
        _body.Children.Add(_pageFrame);
        Grid.SetColumnSpan(_sidebarScrim, 2);
        _sidebarScrim.Tapped += (_, _) => SetOverlay(false);
        _body.Children.Add(_sidebarScrim);
        _sidebarHost.Child = _sidebar.Root;
        _sidebarHost.HorizontalAlignment = HorizontalAlignment.Left;
        _body.Children.Add(_sidebarHost);
        _body.SizeChanged += (_, _) => LayOutSidebar();
        LayOutSidebar();
    }

    /// <summary>Docked (a 250 px column, shown or hidden by the toggle) at 800 px and up; below that hidden, and opened over the page.</summary>
    private void LayOutSidebar()
    {
        bool narrow = _body.ActualWidth > 0 && _body.ActualWidth < Sidebar.NarrowBelow;
        if (narrow != _narrow)
        {
            _narrow = narrow;
            _overlayOpen = false;
        }

        if (_narrow)
        {
            _sidebarColumn.Width = new GridLength(0);
            Grid.SetColumnSpan(_sidebarHost, 2);
            _sidebarHost.Style = Ui.Style("DsSidebarOverlay");
            Ui.Show(_sidebarHost, _overlayOpen);
            Ui.Show(_sidebarScrim, _overlayOpen);
        }
        else
        {
            _sidebarColumn.Width = new GridLength(_sidebarWanted ? Sidebar.PaneWidth : 0);
            Grid.SetColumnSpan(_sidebarHost, 1);
            _sidebarHost.Style = Ui.Style("DsSidebarDocked");
            Ui.Show(_sidebarHost, _sidebarWanted);
            Ui.Show(_sidebarScrim, false);
        }

        string label = PaneOpen ? "Hide the sidebar" : "Show the sidebar";
        AutomationProperties.SetName(_sidebarButton, label);
        Ui.Tip(_sidebarButton, label);
    }

    private void SetOverlay(bool open)
    {
        if (!_narrow || _overlayOpen == open)
        {
            return;
        }

        _overlayOpen = open;
        LayOutSidebar();
        if (open)
        {
            Motion.FadeIn(_sidebarHost);
        }
    }

    /// <summary>Shows or hides the sidebar (the title bar's toggle does the same); on a narrow window it opens over the page.</summary>
    public void SetPaneOpen(bool open)
    {
        if (_narrow)
        {
            SetOverlay(open);
            return;
        }

        if (_sidebarWanted == open)
        {
            return;
        }

        _sidebarWanted = open;
        LayOutSidebar();
        if (open)
        {
            Motion.FadeIn(_sidebarHost);
        }
    }

    /// <summary>True while the sidebar is on screen (docked, or open over the page).</summary>
    public bool PaneOpen => _narrow ? _overlayOpen : _sidebarWanted;

    /// <summary>True when the window is narrow enough for the sidebar to open over the page.</summary>
    public bool SidebarIsOverlay => _narrow;

    /// <summary>The sub-rows shown under a section right now (tests and the screenshot tour).</summary>
    public IReadOnlyList<string> SubRowTags(string placeId) => _sidebar.SubRowTags(placeId);

    /// <summary>The place whose row paints the accent fill (the settled highlight); null when none or several do.</summary>
    public string? HighlightedPlace => _sidebar.HighlightedPlace;

    /// <summary>The sub-row with the quiet fill in a section; null when none.</summary>
    public string? HighlightedSubRow(string placeId) => _sidebar.HighlightedSubRow(placeId);

    /// <summary>Where a sidebar row (a place id, or a sub-row tag) is in the window; null when it is not there or not laid out.</summary>
    public Rect? SidebarRowBounds(string key)
        => _sidebar.Row(key) is { ActualHeight: > 0 } row ? row.TransformToVisual(_root).TransformBounds(new Rect(0, 0, row.ActualWidth, row.ActualHeight)) : null;

    /// <summary>How the sidebar is laid out, for the tour log.</summary>
    public string DescribeRoom() => _sidebar.Describe();

    /// <summary>Logs how the sidebar follows the model (smoke test).</summary>
    public bool TraceNavigation
    {
        get => _sidebar.Trace;
        set => _sidebar.Trace = value;
    }

    /// <summary>
    /// Opens a place by invoking its sidebar row: the same path a click takes (the model, then the page, then the sidebar follows).
    /// Throws when the row does not exist or the page did not change.
    /// </summary>
    public async Task SelectPlaceAsync(string id)
    {
        _sidebar.Click(id);
        await WaitForRenderAsync();
        if (_model.Current != id)
        {
            throw new InvalidOperationException($"Clicking '{id}' in the sidebar opened '{_model.Current}'.");
        }
    }

    /// <summary>
    /// Every place must have a sidebar row that is really on screen: laid out (height and width above zero), inside the window, and not
    /// scrolled or clipped out of the sidebar; and no row may exist for a place that is not offered. When the sidebar is hidden on
    /// purpose (the toggle), its toggle button must be on screen instead. Returns what is wrong (empty when all is well).
    /// </summary>
    public IReadOnlyList<string> VerifyNavigation(IEnumerable<string> expected)
    {
        var problems = new List<string>();
        _root.UpdateLayout();
        double windowWidth = _root.ActualWidth;
        double windowHeight = _root.ActualHeight;
        string[] ids = [.. expected];
        if (!PaneOpen)
        {
            if (_sidebarButton.ActualHeight <= 0 || _sidebarButton.Visibility != Visibility.Visible)
            {
                problems.Add("the sidebar is hidden and its toggle button is not on screen");
            }

            return problems;
        }

        foreach (string id in ids)
        {
            if (_sidebar.Row(id) is not { } item)
            {
                problems.Add($"{id}: no sidebar row");
                continue;
            }

            if (item.Visibility != Visibility.Visible || item.ActualHeight <= 0 || item.ActualWidth <= 0)
            {
                problems.Add($"{id}: not laid out ({item.ActualWidth:0} x {item.ActualHeight:0}, {item.Visibility})");
                continue;
            }

            Rect bounds = item.TransformToVisual(_root).TransformBounds(new Rect(0, 0, item.ActualWidth, item.ActualHeight));
            if (bounds.Left < -0.5 || bounds.Top < -0.5 || bounds.Right > windowWidth + 0.5 || bounds.Bottom > windowHeight + 0.5)
            {
                problems.Add($"{id}: outside the window (row {bounds.Left:0},{bounds.Top:0} to {bounds.Right:0},{bounds.Bottom:0}; window {windowWidth:0} x {windowHeight:0})");
            }

            for (DependencyObject? parent = VisualTreeHelper.GetParent(item); parent is not null; parent = VisualTreeHelper.GetParent(parent))
            {
                if (parent is ScrollViewer { ActualHeight: > 0 } viewer)
                {
                    Rect inViewer = item.TransformToVisual(viewer).TransformBounds(new Rect(0, 0, item.ActualWidth, item.ActualHeight));
                    if (inViewer.Top < -0.5 || inViewer.Bottom > viewer.ActualHeight + 0.5)
                    {
                        problems.Add($"{id}: scrolled or clipped out of the sidebar (row {inViewer.Top:0} to {inViewer.Bottom:0} in a viewer {viewer.ActualHeight:0} high)");
                    }
                }
            }
        }

        foreach (string extra in _sidebar.RowIds.Except(ids))
        {
            problems.Add($"{extra}: has a sidebar row but is not an offered place");
        }

        return problems;
    }

    /// <summary>One line for the logs: each row's id and where it is.</summary>
    public string DescribeNavigation(IEnumerable<string> ids)
        => string.Join("; ", ids.Select(id => SidebarRowBounds(id) is { } b ? $"{id} y={b.Top:0}..{b.Bottom:0}" : $"{id} MISSING"));

    private void ShowPage()
    {
        _pageSubs.Dispose();
        _pageSubs = new Subscriptions();
        string id = _model.Current;
        if (TraceNavigation)
        {
            Log.Write($"show page '{id}'; sidebar {DescribeSelection()}");
        }

        bool changed = _shownPage is not null && _shownPage != id;
        _shownPage = id;
        _pageMotion?.Cancel();
        _page.Child = id switch
        {
            "cleanup" => CleanUpView.Build(_model, _pageSubs, this),
            "projects" => ProjectsView.Build(_model, _pageSubs, this),
            "health" => HealthView.Build(_model, _pageSubs, this),
            "history" => HistoryView.Build(_model, _pageSubs, this),
            "settings" => SettingsView.Build(_model, _pageSubs, this),
            _ => HomeView.Build(_model, _pageSubs, this),
        };
        if (changed)
        {
            // A new screen eases in (220 ms); the very first one and every screenshot appear at once.
            var move = (TranslateTransform)_page.RenderTransform;
            _pageMotion = Motion.Run(Motion.ScreenMs, Ease.InOut, t =>
            {
                _page.Opacity = t;
                move.Y = (1 - t) * Tokens.Space2;
            });
        }
    }

    private void UpdateSheet()
    {
        string? kind = _model.ShowWelcome ? "welcome" : _model.Review.IsOpen ? "review"
            : _model.Projects.Sheet != ProjectSheet.None ? "projects:" + _model.Projects.Sheet : null;
        if (kind == _sheetKind)
        {
            return;
        }

        _sheetKind = kind;
        _sheetSubs.Dispose();
        _sheetSubs = new Subscriptions();
        _sheetMotion?.Cancel();
        if (kind is null)
        {
            // Closing: the sheet fades out with its last content, then goes (as the Mac's sheets do).
            _sidebar.IsEnabled = true;
            if (_sheetLayer.Visibility == Visibility.Visible && Motion.Enabled)
            {
                _sheetLayer.IsHitTestVisible = false;
                double from = _sheetLayer.Opacity;
                _sheetMotion = Motion.Run(Motion.SwapMs, Ease.InOut, t => _sheetLayer.Opacity = Motion.Lerp(from, 0, t), () =>
                {
                    _sheet.Child = null;
                    Ui.Show(_sheetLayer, false);
                    _sheetLayer.Opacity = 1;
                    _sheetLayer.IsHitTestVisible = true;
                });
                return;
            }

            _sheet.Child = null;
            Ui.Show(_sheetLayer, false);
            return;
        }

        _sheetLayer.IsHitTestVisible = true;
        _sheet.Child = kind switch
        {
            "welcome" => WelcomeSheet.Build(_model, _sheetSubs),
            "review" => ReviewSheet.Build(_model, _sheetSubs, this),
            not null when kind.StartsWith("projects:", StringComparison.Ordinal) => ProjectSheets.Build(_model, _sheetSubs, this),
            _ => null,
        };
        bool open = kind is not null;
        Ui.Show(_sheetLayer, open);
        _sidebar.IsEnabled = !open;
        if (open)
        {
            _sheetMotion = Motion.Run(Motion.SwapMs, Ease.InOut, t => _sheetLayer.Opacity = t);
        }
        if (open && _sheet.Child is FrameworkElement content)
        {
            content.Loaded += (_, _) => FocusFirst(content);
        }
    }

    private static void FocusFirst(DependencyObject root)
    {
        if (FocusManager.FindFirstFocusableElement(root) is Control control)
        {
            control.Focus(FocusState.Programmatic);
        }
    }

    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.Escape)
        {
            return;
        }

        if (_overlayOpen)
        {
            SetOverlay(false);
            e.Handled = true;
        }
        else if (_sheetKind is not null && _sheetKind.StartsWith("projects:", StringComparison.Ordinal))
        {
            if (!SheetBusy)
            {
                _model.Projects.CloseSheet();
            }

            e.Handled = true;
        }
        else if (_sheetKind == "review" && _model.Review.Stage != ReviewStage.Cleaning)
        {
            _model.Review.Close();
            e.Handled = true;
        }
        else if (_sheetKind is null && ActivePanel is { IsOpen: true } panel && panel.HandleKey(e.Key))
        {
            e.Handled = true;
        }
        else if (_sheetKind is null && _model.CleanUp.Inspected is not null)
        {
            _model.CleanUp.Inspected = null;
            e.Handled = true;
        }
    }
}
