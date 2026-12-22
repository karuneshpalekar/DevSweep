using DevSweep.Core.Cleaning;
using DevSweep.Core.Detectors.Projects;
using DevSweep.Core.Locations;
using DevSweep.Core.Packs.Detectors;
using DevSweep.Core.Packs.Locations;
using DevSweep.Core.Safety;
using Xunit;

namespace DevSweep.Core.Tests.Packs;

/// <summary>P14 (Mac 56c0bae): the parsers and rules behind more caches, AI tool builds, emulators and the pre-remove checks.</summary>
public sealed class MoreCachesTests
{
    [Theory]
    [InlineData("2.0.31", "2.0.31")]
    [InlineData("2.0.31.exe", "2.0.31")]
    [InlineData("2025.09.04-fc40cd1", "2025.09.04-fc40cd1")]
    public void A_builds_version_is_its_name_without_exe(string name, string version)
        => Assert.Equal(version, AgentVersionsDetector.VersionOf(name));

    [Fact]
    public void Emulator_names_and_api_levels_come_from_config_ini()
    {
        const string config = "avd.ini.displayname=Pixel 6 Pro\r\nimage.sysdir.1=system-images\\android-33\\google_apis\\x86_64\\\r\n";

        Assert.Equal("Pixel 6 Pro", AndroidEmulatorsDetector.DisplayName("Pixel_6_Pro_API_33", config));
        Assert.Equal("Pixel 8 API 34", AndroidEmulatorsDetector.DisplayName("Pixel_8_API_34", null));
        Assert.Equal("API 33", AndroidEmulatorsDetector.ApiLevel(config));
        Assert.Null(AndroidEmulatorsDetector.ApiLevel("hw.ramSize=2048"));
    }

    [Theory]
    [InlineData(0, "today")]
    [InlineData(1, "yesterday")]
    [InlineData(10, "10 days ago")]
    [InlineData(61, "2 months ago")]
    [InlineData(158, "5 months ago")]
    [InlineData(400, "a year ago")]
    [InlineData(800, "2 years ago")]
    public void Last_used_reads_as_words(int days, string text) => Assert.Equal(text, AndroidEmulatorsDetector.Ago(TimeSpan.FromDays(days)));

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1_000_000, 0)]
    [InlineData(1_500_000, 1)]
    [InlineData(2_000_000, 1)]
    [InlineData(3_000_000, 2)]
    [InlineData(1_000_000_000, 10)]
    public void Sizes_fall_in_classes_that_double(long bytes, int sizeClass) => Assert.Equal(sizeClass, Cleaner.SizeClass(bytes));

    [Theory]
    [InlineData(500_000_000L, 900_000_000L, true)] // one class up: a cache keeps filling
    [InlineData(500_000_000L, 2_100_000_000L, false)] // four times bigger: not what was reviewed
    [InlineData(1_000_000L, 40_000_000L, true)] // small items are noisy: under 64 MB of growth is never refused
    [InlineData(1_000_000L, 90_000_000L, false)]
    [InlineData(2_000_000_000L, 100_000L, true)] // smaller is always fine
    public void An_item_may_grow_a_little_between_scan_and_clean(long scanned, long now, bool fine)
        => Assert.Equal(fine, Cleaner.StillAboutTheSize(scanned, now));

    [Fact]
    public void Excluded_folders_cover_themselves_and_everything_inside()
    {
        List<string> folders = ExcludedFolders.Normalize([@"D:\client-work\", @"C:\Users\Dev\Secret", "relative", "  ", @"d:\CLIENT-WORK"]);

        Assert.Equal([@"D:\client-work", @"C:\Users\Dev\Secret"], folders);
        Assert.True(ExcludedFolders.Contains(@"D:\client-work", folders));
        Assert.True(ExcludedFolders.Contains(@"d:\client-work\app\node_modules", folders));
        Assert.False(ExcludedFolders.Contains(@"D:\client-work-2\node_modules", folders));
        Assert.False(ExcludedFolders.Contains(@"C:\Users\Dev", folders));
        Assert.True(ExcludedFolders.Contains(@"E:\anything", ExcludedFolders.Normalize([@"E:\"])));
        Assert.False(ExcludedFolders.Contains(@"C:\x", []));
        Assert.True(ExcludedFolders.Touches(@"C:\Users\Dev", folders));
        Assert.True(ExcludedFolders.Touches(@"D:\client-work\app", folders));
        Assert.False(ExcludedFolders.Touches(@"C:\Users\Dev\Secrets", folders));
    }

    [Fact]
    public void Excluded_folders_are_kept_in_their_file()
    {
        string folder = Path.Join(Path.GetTempPath(), "devsweep-excluded-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new ExcludedFolders(ExcludedFolders.FileUnder(folder));
            Assert.Empty(store.Folders);

            store.Add(@"D:\client-work");
            store.Add(@"D:\client-work\"); // the same folder
            store.Add(@"E:\vm");
            Assert.Equal([@"D:\client-work", @"E:\vm"], new ExcludedFolders(store.File).Folders);

            store.Remove(@"d:\client-work");
            Assert.Equal([@"E:\vm"], store.Folders);
            Assert.Empty(new ExcludedFolders(null).Save([@"C:\x"]).Except([@"C:\x"]));
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    [Fact]
    public void Conda_takes_the_first_full_path_of_conda_pkgs_dirs()
    {
        var env = new FixedEnvironment { ReadRealFiles = false };
        var registry = new LocationRegistry(env, [.. BuiltInLocations.All(), .. PackLocations.All()]);
        Assert.Null(registry.Resolve("condaPkgs").Path);

        env.Variables["CONDA_PKGS_DIRS"] = @"relative;""D:\conda\pkgs"",E:\more";
        Assert.Equal(@"D:\conda\pkgs", new LocationRegistry(env, [.. BuiltInLocations.All(), .. PackLocations.All()]).Resolve("condaPkgs").Path);
    }

    [Theory]
    [InlineData("bunCache", "BUN_INSTALL", @"D:\bun", @"D:\bun\install\cache")]
    [InlineData("bunCache", "BUN_INSTALL_CACHE_DIR", @"D:\bun-cache", @"D:\bun-cache")]
    [InlineData("denoDir", "DENO_DIR", @"D:\deno", @"D:\deno")]
    [InlineData("pubCache", "PUB_CACHE", @"D:\pub", @"D:\pub")]
    [InlineData("codexHome", "CODEX_HOME", @"D:\codex", @"D:\codex")]
    [InlineData("terraformPluginCache", "TF_PLUGIN_CACHE_DIR", @"D:\tf", @"D:\tf")]
    [InlineData("androidUserHome", "ANDROID_USER_HOME", @"D:\android", @"D:\android")]
    public void Tool_variables_move_the_new_locations(string root, string variable, string value, string expected)
    {
        var env = FixedEnvironment.UnderRoot(@"C:\M", readRealFiles: false);
        env.Variables[variable] = value;

        Assert.Equal(expected, new LocationRegistry(env, [.. BuiltInLocations.All(), .. PackLocations.All()]).Resolve(root).Path);
    }

    [Theory]
    [InlineData("bunCache", @"\.bun\install\cache")]
    [InlineData("denoDir", @"\deno")]
    [InlineData("pubCache", @"\Pub\Cache")]
    [InlineData("poetryCache", @"\pypoetry\Cache")]
    [InlineData("pdmCache", @"\pdm\pdm\Cache")]
    [InlineData("zigCache", @"\zig")]
    [InlineData("puppeteerCache", @"\.cache\puppeteer")]
    public void New_locations_have_windows_defaults(string root, string ending)
    {
        var env = FixedEnvironment.UnderRoot(@"C:\M", readRealFiles: false);

        string? path = new LocationRegistry(env, [.. BuiltInLocations.All(), .. PackLocations.All()]).Resolve(root).Path;

        Assert.NotNull(path);
        Assert.EndsWith(ending, path, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Build_folder_names_are_checked_against_git()
    {
        Assert.True(GitTracked.IsBuildFolder(@"D:\src\app\build"));
        Assert.True(GitTracked.IsBuildFolder(@"D:\src\app\node_modules\"));
        Assert.True(GitTracked.IsBuildFolder(@"D:\src\app\.build"));
        Assert.False(GitTracked.IsBuildFolder(@"D:\src\app\src"));
        Assert.Null(GitTracked.Refusal(@"D:\src\app\src"));
    }

    [Fact]
    public void Commands_are_found_in_tool_folders_when_not_on_path()
    {
        IReadOnlyList<string> unchanged = Cleaner.WithFullProgramPath([@"C:\Tools\uv.exe", "cache", "clean"], @"C:\Users\Dev");
        Assert.Equal(@"C:\Tools\uv.exe", unchanged[0]);
        Assert.Equal(["no-such-tool-p14", "x"], Cleaner.WithFullProgramPath(["no-such-tool-p14", "x"], @"C:\Users\Dev"));
        Assert.Contains(@".local\bin", Cleaner.ToolFolders);
        Assert.Contains(@".cargo\bin", Cleaner.ToolFolders);
    }

    [Fact]
    public void The_cachedir_signature_is_the_standard_one()
        => Assert.Equal("Signature: 8a477f597d28d172789f06886806bc55", ArtifactKinds.CacheDirSignature);
}
