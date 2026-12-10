using DevSweep.App.ViewModels.Settings;
using DevSweep.Core.Modules;
using DevSweep.Core.Projects;
using DevSweep.Core.Projects.Actions;
using DevSweep.Core.Projects.Discovery;
using DevSweep.Core.Projects.Editors;
using DevSweep.Core.Projects.Git;
using DevSweep.Core.Projects.GitHub;
using DevSweep.Core.Projects.Storage;

namespace DevSweep.App.ViewModels.Places;

/// <summary>The real Projects source: M3c's <see cref="ProjectsService"/>, each tab only when its flag is on.</summary>
public sealed class CoreProjectsSource(ProjectsService service, Func<IReadOnlyList<string>?> roots, AppSettingsStore? settings = null) : IProjectsSource
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    public ProjectsFeatures Features => service.Features;

    /// <summary>The Projects source when <c>module:projects</c> is on; null otherwise.</summary>
    public static CoreProjectsSource? From(DevSweepEngine engine, Func<IReadOnlyList<string>?> roots, AppSettingsStore? settings = null)
        => ProjectsService.Create(engine, Http) is { } service ? new CoreProjectsSource(service, roots, settings) : null;

    public Task<ProjectsReport> LoadAsync(CancellationToken cancellationToken) => LoadAsync(null, cancellationToken);

    public async Task<ProjectsReport> LoadAsync(IProgress<ProjectsScanUpdate>? updates, CancellationToken cancellationToken)
    {
        IReadOnlyList<string>? extra = roots();
        // The editors are looked for once, here, so opening a project's panel never waits for it.
        _ = Task.Run(() => service.Editors(), CancellationToken.None);
        ProjectsSnapshot snapshot = await Task.Run(
            () => service.ScanAsync(new ProjectsScanOptions { ExtraRoots = extra, IncludeGitHub = Features.Accounts, Updates = updates }, cancellationToken),
            cancellationToken).ConfigureAwait(false);
        return new ProjectsReport(snapshot, Features.Activity ? service.Activity() : []);
    }

    public Task<ProjectsReport?> CachedAsync(CancellationToken cancellationToken)
        => Task.Run<ProjectsReport?>(() => service.CachedSnapshot() is { } snapshot ? new ProjectsReport(snapshot, Features.Activity ? service.Activity() : []) : null, cancellationToken);

    public Task<Project?> InspectAsync(string folder, RemoteRepo? remote, CancellationToken cancellationToken)
        => Task.Run(() => service.InspectProjectAsync(folder, remote, cancellationToken), cancellationToken);

    /// <summary>The Cleanup list with the sizes the refresh measured (exact measuring happens only for what is removed).</summary>
    public Task<IdleCleanupResult> IdleAsync(ProjectsSnapshot snapshot, int days, CancellationToken cancellationToken)
        => Task.Run(() => service.IdleAsync(snapshot, days, exact: false, cancellationToken), cancellationToken);

    public void Push(Project project, GitHubAccounts? accounts) => service.Push(project, accounts);

    public void SignIn(string? activeBefore) => service.SignIn(null, null, activeBefore);

    public void SignIn(string? login, GitIdentity? identity, string? activeBefore) => service.SignIn(login, identity, activeBefore);

    public void InstallGitHubCli() => ProjectsService.InstallGitHubCli();

    public ProjectsPreferences Preferences
        => new(service.Store.State.DeepSearchConsent, service.Store.State.SearchRemovableDrives, service.Store.State.DefaultEditor, service.WorkspaceRoot, Folders());

    public IReadOnlyList<EditorInfo> Editors => service.Editors();

    public void SetDefaultEditor(string? id) => service.SetDefaultEditor(id);

    public void SetDeepSearchConsent(bool allowed) => service.SetDeepSearchConsent(allowed);

    public void SetSearchRemovable(bool include) => service.SetSearchRemovableDrives(include);

    public void SetWorkspaceRoot(string folder) => service.SetWorkspaceRoot(folder);

    public void AddSearchFolder(string folder)
    {
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        if (settings is not null)
        {
            settings.Update(s => s with { ProjectFolders = [.. s.ProjectFolders.Where(f => !string.Equals(f, full, StringComparison.OrdinalIgnoreCase)), full] });
            return;
        }

        service.Store.Update(s => s with { ProjectRoots = [.. s.ProjectRoots.Where(f => !string.Equals(f, full, StringComparison.OrdinalIgnoreCase)), full] });
    }

    public void RemoveSearchFolder(string folder)
    {
        settings?.Update(s => s with { ProjectFolders = [.. s.ProjectFolders.Where(f => !string.Equals(f, folder, StringComparison.OrdinalIgnoreCase))] });
        service.Store.Update(s => s with { ProjectRoots = [.. s.ProjectRoots.Where(f => !string.Equals(f, folder, StringComparison.OrdinalIgnoreCase))] });
    }

    public Task<DeepSearchOutcome> DeepSearchAsync(IProgress<DeepSearchProgress>? progress, CancellationToken cancellationToken)
        => service.DeepSearchAsync(progress, cancellationToken: cancellationToken);

    public Task<RemovalSafety> CheckAsync(Project project, bool fetch, CancellationToken cancellationToken)
        => Task.Run(() => service.CheckAsync(project.LocalPath ?? throw new InvalidOperationException($"{project.NameWithOwner} isn't on this PC."), fetch,
            project.Account, cancellationToken), cancellationToken);

    public string OpenInEditor(Project project) => service.OpenInEditor(project);

    public Task<RemoveResult> RemoveAsync(Project project, bool acknowledgeLoss, CancellationToken cancellationToken)
        => Task.Run(() => service.RemoveAsync(project, acknowledgeLoss: acknowledgeLoss, cancellationToken: cancellationToken), cancellationToken);

    public DownloadPlan PlanDownload(Project project, CloneStrategy strategy, string? destination, string? account)
        => service.PlanDownload(project, strategy, destination, account);

    public Task<DownloadResult> DownloadAsync(Project project, CloneStrategy strategy, string? destination, string? account, CancellationToken cancellationToken)
        => Task.Run(() => service.DownloadAsync(project, strategy, destination, account, cancellationToken: cancellationToken), cancellationToken);

    public Task<PublishPreview> PreviewPublishAsync(PublishRequest request, CancellationToken cancellationToken)
        => service.PreviewPublishAsync(request, cancellationToken);

    public Task<PublishResult> PublishAsync(PublishRequest request, CancellationToken cancellationToken) => Task.Run(() => service.PublishAsync(request, cancellationToken), cancellationToken);

    public Task<(RemoteRepo? Repo, string? Error)> AddByUrlAsync(string text, CancellationToken cancellationToken) => service.AddByUrlAsync(text, cancellationToken);

    public void SaveIdentity(string account, GitIdentity identity) => service.SaveIdentity(account, identity);

    public IReadOnlyList<ActivityEntry> Activity() => Features.Activity ? service.Activity() : [];

    private IReadOnlyList<string> Folders()
        => [.. (settings?.Current.ProjectFolders ?? []).Concat(service.Store.State.ProjectRoots).Distinct(StringComparer.OrdinalIgnoreCase)];
}
