using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DevSweep.App.Pages;

/// <summary>
/// The last look before anything changes: every item, how it will be removed,
/// and which programs must quit. Cleaning only starts from here.
/// </summary>
public sealed class ReviewDialog : ContentDialog
{
    readonly Plan plan;
    readonly StackPanel body = new() { Spacing = 10 };
    readonly TextBlock progress = new() { Opacity = 0.7, TextWrapping = TextWrapping.Wrap };

    public ReviewDialog(Plan plan)
    {
        this.plan = plan;
        Title = $"Clean {plan.Items.Count} item{(plan.Items.Count == 1 ? "" : "s")} · {Sizes.Format(plan.Size)}";
        PrimaryButtonText = "Clean";
        CloseButtonText = "Cancel";
        DefaultButton = ContentDialogButton.Close;

        var blocking = plan.BlockingApps;
        if (blocking.Count > 0)
        {
            body.Children.Add(new InfoBar
            {
                Severity = InfoBarSeverity.Warning, IsOpen = true, IsClosable = false,
                Title = $"Quit {string.Join(", ", blocking)} first",
                Message = "Items that need them closed are skipped while they run.",
            });
        }
        foreach (var item in plan.Items)
        {
            var row = new StackPanel();
            row.Children.Add(new TextBlock { Text = $"{item.Finding.Title} · {item.Finding.SizeText}", FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            row.Children.Add(new TextBlock { Text = $"{item.Action.DisplayLabel}. {item.Action.DisplayDetail}", Opacity = 0.7, TextWrapping = TextWrapping.Wrap });
            if (item.ExcludedParts.Count > 0)
                row.Children.Add(new TextBlock { Text = $"{item.ExcludedParts.Count} {item.Finding.Parts?.FirstOrDefault()?.Kind ?? "parts"} left out", Opacity = 0.7 });
            body.Children.Add(row);
        }
        body.Children.Add(new TextBlock
        {
            Text = "Before removing each item, DevSweep checks it again: still there, not in use, inside your user folder and about the size you reviewed.",
            TextWrapping = TextWrapping.Wrap, Opacity = 0.7,
        });
        body.Children.Add(progress);
        Content = new ScrollViewer { Content = body, MaxHeight = 480 };
    }

    /// <summary>Carries out the plan through devsweep.exe.</summary>
    public async Task<List<Outcome>> RunAsync()
    {
        var report = new Progress<string>(line => progress.Text = line.Replace("cleaning: ", "Cleaning "));
        try { return await AppState.Shared.Cli.ApplyAsync(plan, report); }
        catch (Exception ex) { return new() { new Outcome { Id = "", Succeeded = false, Message = ex.Message } }; }
    }
}
