using DevSweep.App.ViewModels;
using DevSweep.App.ViewModels.Places;
using DevSweep.App.ViewModels.Sample;
using DevSweep.Core.Projects;
using DevSweep.Core.Projects.Actions;
using DevSweep.Core.Projects.Discovery;
using DevSweep.Core.Projects.Editors;
using DevSweep.Core.Projects.Git;
using DevSweep.Core.Projects.GitHub;
using DevSweep.Core.Projects.Storage;
using Xunit;

namespace DevSweep.App.Tests;

/// <summary>
/// A Projects source whose refresh the test drives stage by stage: it hands out the cached list, sends the updates the test asks for,
/// and finishes when the test says so. Everything else is the sample backend.
/// </summary>
internal sealed class StagedSource : IProjectsSource
{
    private readonly IProjectsSource _inner = new SampleBackend();
    private TaskCompletionSource<ProjectsReport> _finish = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _running;

    public ProjectsReport? Cached { get; set; }

    public IProgress<ProjectsScanUpdate>? Updates { get; private set; }

    public int Loads { get; private set; }

    public int MostAtOnce { get; private set; }

    public int Inspections { get; private set; }

    public ProjectsFeatures Features => _inner.Features;

    public ProjectsPreferences Preferences => _inner.Preferences;

    public IReadOnlyList<EditorInfo> Editors => _inner.Editors;

    /// <summary>Ends the running refresh with this report.</summary>
    public void Finish(ProjectsSnapshot snapshot)
    {
        TaskCompletionSource<ProjectsReport> finish = _finish;
        _finish = new TaskCompletionSource<ProjectsReport>(TaskCreationOptions.RunContinuationsAsynchronously);
        finish.SetResult(new ProjectsReport(snapshot, []));
    }

    public Task<ProjectsReport?> CachedAsync(CancellationToken cancellationToken) => Task.FromResult(Cached);

    public Task<ProjectsReport> LoadAsync(CancellationToken cancellationToken) => LoadAsync(null, cancellationToken);

    public async Task<ProjectsReport> LoadAsync(IProgress<ProjectsScanUpdate>? updates, CancellationToken cancellationToken)
    {
        Updates = updates;
        Loads++;
        MostAtOnce = Math.Max(MostAtOnce, ++_running);
        try
        {
            return await _finish.Task;
        }
        finally
        {
            _running--;
        }
    }

    public Task<Project?> InspectAsync(string folder, RemoteRepo? remote, CancellationToken cancellationToken)
    {
        Inspections++;
        return _inner.InspectAsync(folder, remote, cancellationToken);
    }

    public Task<IdleCleanupResult> IdleAsync(ProjectsSnapshot snapshot, int days, CancellationToken cancellationToken) => _inner.IdleAsync(snapshot, days, cancellationToken);

    public void Push(Project project, GitHubAccounts? accounts) => _inner.Push(project, accounts);

    public void SignIn(string? activeBefore) => _inner.SignIn(activeBefore);

    public void SignIn(string? login, GitIdentity? identity, string? activeBefore) => _inner.SignIn(login, identity, activeBefore);

    public void InstallGitHubCli() => _inner.InstallGitHubCli();

    public void SetDefaultEditor(string? id) => _inner.SetDefaultEditor(id);

    public void SetDeepSearchConsent(bool allowed) => _inner.SetDeepSearchConsent(allowed);

    public void SetSearchRemovable(bool include) => _inner.SetSearchRemovable(include);

    public void SetWorkspaceRoot(string folder) => _inner.SetWorkspaceRoot(folder);

    public void AddSearchFolder(string folder) => _inner.AddSearchFolder(folder);

    public void RemoveSearchFolder(string folder) => _inner.RemoveSearchFolder(folder);

    public Task<DeepSearchOutcome> DeepSearchAsync(IProgress<DeepSearchProgress>? progress, CancellationToken cancellationToken) => _inner.DeepSearchAsync(progress, cancellationToken);

    public Task<RemovalSafety> CheckAsync(Project project, bool fetch, CancellationToken cancellationToken) => _inner.CheckAsync(project, fetch, cancellationToken);

    public string OpenInEditor(Project project) => _inner.OpenInEditor(project);

    public Task<RemoveResult> RemoveAsync(Project project, bool acknowledgeLoss, CancellationToken cancellationToken) => _inner.RemoveAsync(project, acknowledgeLoss, cancellationToken);

    public DownloadPlan PlanDownload(Project project, CloneStrategy strategy, string? destination, string? account) => _inner.PlanDownload(project, strategy, destination, account);

    public Task<DownloadResult> DownloadAsync(Project project, CloneStrategy strategy, string? destination, string? account, CancellationToken cancellationToken)
        => _inner.DownloadAsync(project, strategy, destination, account, cancellationToken);

    public Task<PublishPreview> PreviewPublishAsync(PublishRequest request, CancellationToken cancellationToken) => _inner.PreviewPublishAsync(request, cancellationToken);

    public Task<PublishResult> PublishAsync(PublishRequest request, CancellationToken cancellationToken) => _inner.PublishAsync(request, cancellationToken);

    public Task<(RemoteRepo? Repo, string? Error)> AddByUrlAsync(string text, CancellationToken cancellationToken) => _inner.AddByUrlAsync(text, cancellationToken);

    public void SaveIdentity(string account, GitIdentity identity) => _inner.SaveIdentity(account, identity);

    public IReadOnlyList<ActivityEntry> Activity() => _inner.Activity();
}

/// <summary>P10: the cached list first, rows updated in place stage by stage, actions that change one row, and refreshes that never overlap.</summary>
public sealed class ProjectsStagedLoadTests
{
    private static ProjectsSnapshot Sample => SampleData.Projects;

    /// <summary>Waits (up to 5 s) for something the view model does after an update arrives.</summary>
    private static async Task Until(Func<bool> condition, string what)
    {
        for (int i = 0; i < 500 && !condition(); i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.True(condition(), "timed out waiting for: " + what);
    }

    private static ProjectsSnapshot Stage(ProjectsSnapshot snapshot, bool checkedAll) => snapshot with
    {
        Timings = new ProjectsScanTimings { FirstRows = TimeSpan.FromMilliseconds(100), SafetyDone = checkedAll ? TimeSpan.FromSeconds(1) : null, GitHubDone = checkedAll ? TimeSpan.FromSeconds(1) : null },
    };

    [Fact]
    public async Task The_cached_list_shows_first_and_the_subtitle_says_it_is_checking()
    {
        var source = new StagedSource { Cached = new ProjectsReport(Sample, []) };
        var vm = new ProjectsViewModel(source);

        Task load = vm.LoadAsync();
        await Until(() => source.Updates is not null, "the refresh to start");

        Assert.NotNull(vm.Report);
        Assert.Equal(Sample.Projects.Count, vm.All.Count);
        Assert.True(vm.ShowingCached);
        Assert.Equal(ProjectsRefresh.Checking, vm.Refreshing);
        Assert.EndsWith(" · Checking…", vm.Subtitle, StringComparison.Ordinal);
        Assert.Equal(PlaceState.Loading, vm.State);

        source.Finish(Sample);
        await load;
        Assert.False(vm.ShowingCached);
        Assert.Equal(ProjectsRefresh.None, vm.Refreshing);
        Assert.Equal(PlaceState.Ready, vm.State);
        Assert.DoesNotContain("Checking", vm.Subtitle, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rows_update_in_place_stage_by_stage_and_the_list_never_blanks()
    {
        var source = new StagedSource { Cached = new ProjectsReport(Sample, []) };
        var vm = new ProjectsViewModel(source);
        int blanks = 0;
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ProjectsViewModel.Report) && vm.Report is null)
            {
                blanks++;
            }
        };

        Task load = vm.LoadAsync();
        await Until(() => source.Updates is not null, "the refresh to start");

        // Stage A: found, safety pending.
        source.Updates!.Report(new ProjectsScanUpdate(ProjectsScanStage.Discovered, Stage(SampleData.ProjectsPending, checkedAll: false)));
        await Until(() => vm.All.Any(p => p.SafetyPending), "stage A to reach the list");
        Project pending = vm.All.First(p => p.SafetyPending);
        Assert.Null(pending.Safety);
        Assert.Equal("Checking…", ProjectsViewModel.Safety(pending).Text);
        Assert.Equal(Sample.Projects.Count, vm.All.Count);

        // Stage B: every row checked, same rows, same ids.
        source.Updates.Report(new ProjectsScanUpdate(ProjectsScanStage.Checked, Stage(Sample, checkedAll: true)));
        await Until(() => !vm.All.Any(p => p.SafetyPending), "stage B to reach the list");
        Assert.Equal(Sample.Projects.Select(p => p.Id).Order(), vm.All.Select(p => p.Id).Order());
        Assert.NotNull(vm.All.Single(p => p.Id == pending.Id).Safety);
        Assert.Equal(ProjectsRefresh.Measuring, vm.Refreshing);
        Assert.EndsWith(" · Measuring sizes…", vm.Subtitle, StringComparison.Ordinal);

        source.Finish(Sample);
        await load;
        Assert.Equal(0, blanks);
        Assert.Equal(1, source.Loads);
    }

    [Fact]
    public async Task Removing_updates_one_row_without_a_reload()
    {
        var source = new StagedSource();
        var vm = new ProjectsViewModel(source);
        Task load = vm.LoadAsync();
        await Until(() => source.Updates is not null, "the refresh to start");
        source.Finish(Sample);
        await load;
        Project onGitHub = vm.All.Single(p => p.Name == "inventory-api");
        int count = vm.All.Count;

        Assert.True(await vm.RemoveAsync(onGitHub));

        Assert.Equal(1, source.Loads);
        Assert.Equal(count, vm.All.Count);
        Project after = vm.All.Single(p => p.Id == onGitHub.Id);
        Assert.False(after.OnDisk);
        Assert.Null(after.Safety);
        Assert.Equal("Only on GitHub", after.StatusText);
        Assert.Empty(vm.Removing);

        // A folder that was only on this PC leaves the list.
        Project local = vm.All.Single(p => p.Name == "scratch-notes");
        Assert.True(await vm.RemoveAsync(local, acknowledgeLoss: true));
        Assert.DoesNotContain(vm.All, p => p.Id == local.Id);
        Assert.Equal(count - 1, vm.All.Count);
        Assert.Equal(1, source.Loads);
    }

    [Fact]
    public async Task A_removal_during_a_refresh_stays_removed_when_the_next_stage_arrives()
    {
        var source = new StagedSource { Cached = new ProjectsReport(Sample, []) };
        var vm = new ProjectsViewModel(source);
        Task load = vm.LoadAsync();
        await Until(() => source.Updates is not null, "the refresh to start");
        Project safe = vm.All.Single(p => p.Name == "inventory-api");

        Assert.True(await vm.RemoveAsync(safe));
        Assert.False(vm.All.Single(p => p.Id == safe.Id).OnDisk);

        // The refresh found the folder before it went: its next stage must not bring it back.
        source.Updates!.Report(new ProjectsScanUpdate(ProjectsScanStage.Checked, Stage(Sample, checkedAll: true)));
        await Until(() => vm.Refreshing == ProjectsRefresh.Measuring, "the stage to arrive");
        Assert.False(vm.All.Single(p => p.Id == safe.Id).OnDisk);
        source.Finish(Sample);
        await load;
        Assert.False(vm.All.Single(p => p.Id == safe.Id).OnDisk);
    }

    [Fact]
    public async Task A_refresh_asked_for_during_one_is_queued_and_never_overlaps()
    {
        var source = new StagedSource();
        var vm = new ProjectsViewModel(source);

        Task first = vm.LoadAsync();
        await Until(() => source.Updates is not null, "the refresh to start");
        await vm.LoadAsync();
        await vm.LoadAsync();
        Assert.Equal(1, source.Loads);

        source.Finish(Sample);
        await first;
        await Until(() => source.Loads == 2, "the queued refresh to start");
        Assert.True(vm.IsLoading);
        Assert.NotNull(vm.Report);
        source.Finish(Sample);
        await Until(() => !vm.IsLoading, "the queued refresh to end");
        Assert.Equal(2, source.Loads);
        Assert.Equal(1, source.MostAtOnce);
    }

    [Fact]
    public async Task A_download_checks_only_that_folder_again()
    {
        var source = new StagedSource();
        var vm = new ProjectsViewModel(source);
        Task load = vm.LoadAsync();
        await Until(() => source.Updates is not null, "the refresh to start");
        source.Finish(Sample);
        await load;
        Project dotfiles = vm.All.Single(p => p.Name == "dotfiles");
        Assert.False(dotfiles.OnDisk);

        // The sample inspection of the folder returns the project living there; nothing else is checked.
        DownloadResult result = await vm.DownloadAsync(dotfiles, CloneStrategy.Blobless, @"D:\src\inventory-api", "alex", TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded);
        Assert.Equal(1, source.Inspections);
        Assert.Equal(1, source.Loads);
        Assert.Equal(Sample.Projects.Count, vm.All.Count);
    }

    [Fact]
    public void Mark_removed_and_upsert_change_one_row()
    {
        IReadOnlyList<Project> list = Sample.Projects;
        Project github = list.Single(p => p.Name == "inventory-api");
        Project local = list.Single(p => p.Name == "scratch-notes");

        IReadOnlyList<Project> removed = ProjectMerger.MarkRemoved(list, [github.Id, local.Id]);
        Assert.Equal(list.Count - 1, removed.Count);
        Assert.False(removed.Single(p => p.Id == github.Id).OnDisk);

        Project back = github with { LocalSize = 7, Safety = github.Safety };
        IReadOnlyList<Project> upserted = ProjectMerger.Upsert(removed, back);
        Assert.Equal(removed.Count, upserted.Count);
        Assert.Equal(7, upserted.Single(p => p.Id == github.Id).LocalSize);
        Assert.Equal(github.Description, upserted.Single(p => p.Id == github.Id).Description);

        // Published: the folder's "only on this PC" row becomes the GitHub one.
        Project published = local with { Id = "alex/scratch-notes", NameWithOwner = "alex/scratch-notes", OnGitHub = true };
        IReadOnlyList<Project> afterPublish = ProjectMerger.Upsert(list, published);
        Assert.Equal(list.Count, afterPublish.Count);
        Assert.DoesNotContain(afterPublish, p => p.Id == local.Id);
        Assert.Contains(afterPublish, p => p.Id == "alex/scratch-notes" && p.OnDisk);
    }
}
