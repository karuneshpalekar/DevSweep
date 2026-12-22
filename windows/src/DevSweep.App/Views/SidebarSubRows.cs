using DevSweep.App.ViewModels;
using DevSweep.App.ViewModels.Text;

namespace DevSweep.App.Views;

/// <summary>One row under an open section of the sidebar.</summary>
/// <param name="Tag">"place:key", such as <c>cleanup:Caches</c>, <c>cleanup:all</c> or <c>health:Ports</c>.</param>
internal sealed record SubRow(string Tag, string Title, string Count, bool Selected);

/// <summary>
/// The rows under the open section of the sidebar, as on the Mac: Clean up's kinds with their sizes once there is a scan ("All" alone
/// before), then Ignored with its count (there before any scan, read from the saved list), and the tabs of Projects and Health with their counts. Picking one opens the section on it (<see cref="Sidebar"/> draws them).
/// </summary>
internal static class SidebarSubRows
{
    public static bool Has(string placeId) => placeId is "cleanup" or "projects" or "health";

    public static IReadOnlyList<SubRow> For(MainViewModel model, string placeId)
    {
        ArgumentNullException.ThrowIfNull(model);
        return placeId switch
        {
            "cleanup" => CleanUp(model),
            "projects" => [.. model.Projects.Tabs.Select(t =>
                new SubRow("projects:" + t, ProjectsViewModel.TabTitle(t), model.Projects.Count(t), model.Projects.Tab == t))],
            "health" => [.. model.Health.Tabs.Select(t =>
                new SubRow("health:" + t, HealthViewModel.TabTitle(t), model.Health.Count(t), model.Health.Tab == t))],
            _ => [],
        };
    }

    /// <summary>Clean up's rows: the kinds after a scan (just "All" before one), then Ignored.</summary>
    private static List<SubRow> CleanUp(MainViewModel model)
    {
        CleanUpViewModel vm = model.CleanUp;
        bool ignored = vm.ShowingIgnored;
        List<SubRow> rows = model.Scan.HasScanned && vm.Filters.Count > 1
            ? [.. vm.Filters.Select(f => new SubRow("cleanup:" + (f.Kind?.ToString() ?? "all"), f.Title, f.Detail, !ignored && vm.SelectedKind == f.Kind))]
            : [new SubRow("cleanup:all", "All", model.Scan.HasScanned ? vm.All.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty, !ignored)];
        rows.Add(new SubRow("cleanup:ignored", "Ignored", vm.IgnoredCount > 0 ? vm.IgnoredCount.ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty, ignored));
        return rows;
    }

    /// <summary>Selects what a row stands for; returns its place.</summary>
    public static string Open(MainViewModel model, string tag)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(tag);
        int colon = tag.IndexOf(':', StringComparison.Ordinal);
        string place = tag[..colon];
        string key = tag[(colon + 1)..];
        switch (place)
        {
            case "cleanup":
                if (key == "ignored")
                {
                    model.CleanUp.ShowIgnored();
                }
                else
                {
                    model.CleanUp.ShowCleanup(key == "all" ? null : Enum.Parse<CleanupKind>(key));
                }

                break;
            case "projects":
                model.Projects.Tab = Enum.Parse<ProjectsTab>(key);
                break;
            case "health":
                model.Health.Tab = Enum.Parse<HealthTab>(key);
                break;
        }

        return place;
    }
}
