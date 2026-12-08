using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using DevSweep.App.Pages;

namespace DevSweep.App;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        AppWindow.Resize(new Windows.Graphics.SizeInt32(1100, 760));
        Nav.SelectedItem = Nav.MenuItems[0];
    }

    public void Show(string tag)
    {
        Nav.SelectedItem = tag == "settings"
            ? Nav.SettingsItem
            : Nav.MenuItems.OfType<NavigationViewItem>().First(i => (string)i.Tag == tag);
    }

    void OnNavigate(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        var page = args.IsSettingsSelected ? typeof(SettingsPage) : (args.SelectedItemContainer?.Tag as string) switch
        {
            "cleanup" => typeof(CleanUpPage),
            "history" => typeof(HistoryPage),
            _ => typeof(HomePage),
        };
        ContentFrame.Navigate(page);
    }
}
