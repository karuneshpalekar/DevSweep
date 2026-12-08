using System.Reflection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Windows.Storage.Pickers;

namespace DevSweep.App.Pages;

/// <summary>
/// The same lists as the Mac app's Settings, stored by devsweep.exe so the
/// command line follows them too.
/// </summary>
public sealed partial class SettingsPage : Page
{
    readonly DevSweepCli cli = AppState.Shared.Cli;

    public SettingsPage() => InitializeComponent();

    protected override async void OnNavigatedTo(NavigationEventArgs e) => await Load();

    async Task Load()
    {
        try
        {
            Fill(ProjectFolders, await cli.ProjectFoldersAsync(), "None of these folders exist here. Add the folder you keep your projects in.",
                 async f => { var list = await cli.ProjectFoldersAsync(); list.Remove(f); await cli.SetProjectFoldersAsync(list); });
            Fill(Excluded, await cli.ExcludedAsync(), "None.", f => cli.IncludeAsync(f), "Scan again");
            Fill(Ignored, await cli.IgnoredAsync(), "Nothing ignored. Items you choose to always ignore show up here.",
                 f => cli.UnignoreAsync(f), "Stop ignoring");
        }
        catch (Exception ex) { ErrorBar.Message = ex.Message; ErrorBar.IsOpen = true; }
    }

    void Fill(StackPanel panel, List<string> items, string empty, Func<string, Task> remove, string removeLabel = "Remove")
    {
        panel.Children.Clear();
        if (items.Count == 0) panel.Children.Add(new TextBlock { Text = empty, Opacity = 0.7, TextWrapping = TextWrapping.Wrap });
        foreach (var item in items)
        {
            var grid = new Grid { ColumnSpacing = 8 };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.Children.Add(new TextBlock { Text = item, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            var button = new Button { Content = removeLabel };
            button.Click += async (_, _) => { await remove(item); await Changed(); };
            Grid.SetColumn(button, 1);
            grid.Children.Add(button);
            panel.Children.Add(grid);
        }
    }

    async Task Changed()
    {
        await Load();
        _ = AppState.Shared.ScanAsync();
    }

    async Task<string?> PickFolder()
    {
        var picker = new FolderPicker();
        picker.FileTypeFilter.Add("*");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(App.Window));
        return (await picker.PickSingleFolderAsync())?.Path;
    }

    async void OnAddProjectFolder(object sender, RoutedEventArgs e)
    {
        if (await PickFolder() is not { } path) return;
        var list = await cli.ProjectFoldersAsync();
        await cli.SetProjectFoldersAsync(list.Append(path));
        await Changed();
    }

    async void OnResetProjectFolders(object sender, RoutedEventArgs e)
    {
        await cli.SetProjectFoldersAsync(null);
        await Changed();
    }

    async void OnAddExcluded(object sender, RoutedEventArgs e)
    {
        if (await PickFolder() is not { } path) return;
        await cli.ExcludeAsync(path);
        await Changed();
    }

    async void OnCheckUpdates(object sender, RoutedEventArgs e)
    {
        UpdateText.Text = "Checking…";
        UpdateLink.Visibility = Visibility.Collapsed;
        try
        {
            var current = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0";
            var latest = await Updates.LatestAsync();
            if (latest != null && Updates.IsNewer(latest.Version, current))
            {
                UpdateText.Text = $"DevSweep {latest.Version} is available. You have {current}.";
                UpdateLink.NavigateUri = new Uri(latest.WindowsDownload ?? latest.PageUrl);
                UpdateLink.Visibility = Visibility.Visible;
            }
            else UpdateText.Text = $"You have the newest version ({current}).";
        }
        catch (Exception ex) { UpdateText.Text = $"Couldn't check: {ex.Message}"; }
    }
}
