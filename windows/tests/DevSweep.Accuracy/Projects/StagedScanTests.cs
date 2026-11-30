using System.Collections.Concurrent;
using System.Diagnostics;
using DevSweep.Core.Locations;
using DevSweep.Core.Platform;
using DevSweep.Core.Projects;
using DevSweep.Core.Projects.Git;
using DevSweep.Core.Projects.GitHub;
using DevSweep.Core.Projects.Storage;
using DevSweep.Core.Scanning;
using Xunit;

namespace DevSweep.Accuracy.Projects;

/// <summary>
/// P10 on real repositories: 40 clones (three of them large) refreshed in stages. The clones are listed before any size is measured,
/// every clone is checked, every size is measured once, and a second refresh takes every size from the cache without walking a folder.
/// A folder that changed is measured again. The timings of each stage are printed for the CI log.
/// </summary>
public sealed class StagedScanTests(ITestOutputHelper output) : IDisposable
{
    private const int Repos = 40;
    private const int Large = 3;
    private readonly GitFixture _git = new("proj-staged");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _git.Dispose();

    /// <summary>Counts the folders walked (and when) around the real walker.</summary>
    private sealed class CountingMeasurer : IItemMeasurer
    {
        public ConcurrentQueue<(string Path, long At)> Walks { get; } = new();

        public Stopwatch Clock { get; } = Stopwatch.StartNew();

        public WalkResult Measure(string path, SizeMode mode, TimeSpan? timeLimit, CancellationToken cancellationToken)
        {
            Walks.Enqueue((path, Clock.ElapsedMilliseconds));
            return WalkerMeasurer.Instance.Measure(path, mode, timeLimit, cancellationToken);
        }
    }

    private sealed class Recorder(Stopwatch clock) : IProgress<ProjectsScanUpdate>
    {
        public ConcurrentQueue<(ProjectsScanUpdate Update, long At)> Updates { get; } = new();

        public void Report(ProjectsScanUpdate value) => Updates.Enqueue((value, clock.ElapsedMilliseconds));
    }

    private ProjectsService Service(IItemMeasurer measurer)
    {
        var store = new ProjectStore(Path.Join(_git.Root, "state", "projects.json"));
        var environment = new FixedEnvironment { Folders = { ["Profile"] = Path.Join(_git.Root, "profile") } };
        return new ProjectsService(ProjectsFeatures.All, GitCli.Default, FixedGitHubCli.None, new GitHubApi(new HttpClient()), store, environment, measurer: measurer);
    }

    [Fact]
    public async Task Forty_clones_are_listed_before_sizes_and_unchanged_sizes_come_from_the_cache()
    {
        string code = _git.Temp.CreateDirectory("Code");
        var made = Stopwatch.StartNew();
        for (int i = 0; i < Repos; i++)
        {
            string work = _git.Repo(Path.Join("Code", $"repo-{i:00}"), pushed: false, originUrl: $"https://github.com/fixture/repo-{i:00}.git");
            if (i < Large)
            {
                // A large working folder: thousands of files git ignores (like node_modules or build output).
                File.WriteAllText(Path.Join(work, ".gitignore"), "big/\n");
                GitFixture.Git(work, "add", ".gitignore");
                GitFixture.Git(work, "commit", "-q", "-m", "ignore big");
                for (int d = 0; d < 40; d++)
                {
                    string dir = Directory.CreateDirectory(Path.Join(work, "big", $"d{d:00}")).FullName;
                    for (int f = 0; f < 100; f++)
                    {
                        File.WriteAllBytes(Path.Join(dir, $"f{f:000}.bin"), new byte[4096 + f]);
                    }
                }
            }
        }

        output.WriteLine($"made {Repos} repositories ({Large} with 4,000 extra files) in {made.Elapsed.TotalSeconds:0.0} s");

        // ---- First refresh: nothing cached ----
        var measurer = new CountingMeasurer();
        ProjectsService service = Service(measurer);
        var first = new Recorder(measurer.Clock);
        long start = measurer.Clock.ElapsedMilliseconds;
        ProjectsSnapshot snapshot = await service.ScanAsync(new ProjectsScanOptions { Roots = [code], IncludeGitHub = false, Updates = first }, Ct);
        ProjectsScanTimings timings = snapshot.Timings!;
        output.WriteLine("first refresh: " + timings.Line);

        (ProjectsScanUpdate found, long foundAt) = first.Updates.First(u => u.Update.Stage == ProjectsScanStage.Discovered);
        Assert.Equal(Repos, found.Snapshot.Projects.Count(p => p.OnDisk));
        Assert.All(found.Snapshot.Projects.Where(p => p.OnDisk), p => Assert.True(p.SafetyPending && p.Safety is null, p.Name + " was checked before stage A was shown"));
        Assert.All(found.Snapshot.Projects.Where(p => p.OnDisk), p => Assert.True(p.SizePending, p.Name + " had a size before stage A was shown"));
        Assert.All(found.Snapshot.Projects.Where(p => p.OnDisk), p => Assert.StartsWith("fixture/repo-", p.NameWithOwner, StringComparison.Ordinal));
        long firstWalk = measurer.Walks.Min(w => w.At);
        long lastWalk = measurer.Walks.Max(w => w.At);
        output.WriteLine($"stage A reached the caller at {foundAt - start} ms; the first folder walk started at {firstWalk - start} ms, the last at {lastWalk - start} ms");
        Assert.True(foundAt <= firstWalk, "a folder was walked before the clones were listed");
        Assert.True(timings.FirstRows < timings.SafetyDone && timings.SafetyDone <= timings.SizesDone, timings.Line);

        Assert.Equal(Repos, snapshot.Projects.Count(p => p.OnDisk));
        Assert.All(snapshot.Projects.Where(p => p.OnDisk), p =>
        {
            Assert.False(p.SafetyPending, p.Name);
            Assert.False(p.SizePending, p.Name);
            Assert.NotNull(p.Safety);
            Assert.True(p.LocalSize > 0, p.Name);
        });
        Assert.All(snapshot.Projects.Where(p => p.Name is "repo-00" or "repo-01" or "repo-02"), p => Assert.True(p.LocalSize > 4000L * 4096, $"{p.Name}: {p.LocalSize} bytes"));
        Assert.Equal(Repos, measurer.Walks.Select(w => w.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(Repos, timings.SizesMeasured);
        Assert.Contains(first.Updates, u => u.Update.Stage == ProjectsScanStage.Checked);
        Assert.Equal(ProjectsScanStage.Sized, first.Updates.Last().Update.Stage);

        // ---- Second refresh: nothing changed, so no folder is walked ----
        var again = new CountingMeasurer();
        ProjectsService second = Service(again);
        ProjectsSnapshot cached = await second.ScanAsync(new ProjectsScanOptions { Roots = [code], IncludeGitHub = false }, Ct);
        output.WriteLine("second refresh: " + cached.Timings!.Line);
        Assert.Empty(again.Walks);
        Assert.Equal(Repos, cached.Timings.SizesFromCache);
        foreach (Project p in snapshot.Projects.Where(p => p.OnDisk))
        {
            Assert.Equal(p.LocalSize, cached.Projects.Single(c => c.Id == p.Id).LocalSize);
        }

        // ---- A folder that changed is measured again, and only that one ----
        string changed = Path.Join(code, "repo-05");
        Directory.CreateDirectory(Path.Join(changed, "node_modules"));
        File.WriteAllBytes(Path.Join(changed, "node_modules", "pkg.bin"), new byte[200_000]);
        var third = new CountingMeasurer();
        ProjectsSnapshot after = await Service(third).ScanAsync(new ProjectsScanOptions { Roots = [code], IncludeGitHub = false }, Ct);
        output.WriteLine("after one folder changed: " + after.Timings!.Line);
        Assert.Equal([changed], third.Walks.Select(w => w.Path));
        Assert.True(after.Projects.Single(p => p.Name == "repo-05").LocalSize >= cached.Projects.Single(p => p.Name == "repo-05").LocalSize + 200_000);
    }

    [Fact]
    public async Task A_cached_list_never_shows_a_removed_folder_as_present()
    {
        string code = _git.Temp.CreateDirectory("Code");
        string keep = _git.Repo(Path.Join("Code", "keep"), pushed: false, originUrl: "https://github.com/fixture/keep.git");
        string gone = _git.Repo(Path.Join("Code", "gone"), pushed: false, originUrl: "https://github.com/fixture/gone.git");
        ProjectsService service = Service(new CountingMeasurer());
        ProjectsSnapshot snapshot = await service.ScanAsync(new ProjectsScanOptions { ExtraRoots = [code], IncludeGitHub = false }, Ct);
        Assert.Contains(snapshot.Projects, p => p.LocalPath == gone);

        // Moved away behind DevSweep's back (File Explorer): the cached list must not show it on this PC.
        Directory.Move(gone, Path.Join(_git.Root, "moved-away"));
        ProjectsSnapshot cached = Service(new CountingMeasurer()).CachedSnapshot()!;
        Assert.NotNull(cached);
        Assert.Contains(cached.Projects, p => p.LocalPath == keep);
        Assert.DoesNotContain(cached.Projects, p => p.LocalPath == gone);
        Project removed = cached.Projects.Single(p => p.NameWithOwner == "fixture/gone");
        Assert.False(removed.OnDisk);
        output.WriteLine($"cached list: {cached.Projects.Count} projects; fixture/gone shown as {removed.StatusText}");
    }
}
