using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace DevSweep.App.Pages;

public sealed partial class HistoryPage : Page
{
    public HistoryPage() => InitializeComponent();

    protected override async void OnNavigatedTo(NavigationEventArgs e) => await Load();

    async Task Load()
    {
        List.Children.Clear();
        List<HistoryEntry> entries;
        try { entries = await AppState.Shared.Cli.HistoryAsync(); }
        catch (Exception ex) { ErrorBar.Message = ex.Message; ErrorBar.IsOpen = true; return; }
        if (entries.Count == 0) List.Children.Add(new TextBlock { Text = "Nothing yet.", Opacity = 0.7 });
        foreach (var h in entries.OrderByDescending(h => h.Date))
        {
            var grid = new Grid { ColumnSpacing = 12, Padding = new Thickness(12), CornerRadius = new CornerRadius(6),
                                  Background = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["CardBackgroundFillColorDefaultBrush"] };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var text = new StackPanel();
            text.Children.Add(new TextBlock { Text = h.Title, FontWeight = FontWeights.SemiBold });
            var state = h.RestoredAt != null ? " · restored" : "";
            text.Children.Add(new TextBlock { Text = $"{h.Date.LocalDateTime:g} · {h.ActionLabel} · {h.SizeText}{state}", Opacity = 0.7 });
            grid.Children.Add(text);
            if (h.CanRestore)
            {
                var restore = new Button { Content = "Restore", VerticalAlignment = VerticalAlignment.Center };
                restore.Click += async (_, _) =>
                {
                    try { await AppState.Shared.Cli.RestoreAsync(h.Id); }
                    catch (Exception ex) { ErrorBar.Message = ex.Message; ErrorBar.IsOpen = true; }
                    await Load();
                };
                Grid.SetColumn(restore, 1);
                grid.Children.Add(restore);
            }
            List.Children.Add(grid);
        }
    }
}
