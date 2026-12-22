using DevSweep.Core.Cleaning;
using DevSweep.Core.Detectors;
using DevSweep.Core.Rules;
using Xunit;

namespace DevSweep.Core.Tests.Rules;

public sealed class RulePackParserTests
{
    [Fact]
    public void A_valid_rule_is_read_with_every_field()
    {
        RulePack pack = TestSchema.Parse(TestSchema.Rule(extra: "minSizeMB: 25\n    blockers: [\"Thing.exe\"]",
            actions: "- kind: command\n        label: Clean\n        command: [\"thing\", \"clean\"]\n        detail: \"Runs thing clean.\"\n      - kind: delete"));

        Assert.Empty(pack.Errors);
        Rule rule = Assert.Single(pack.Rules);
        Assert.Equal("thing-cache", rule.Id);
        Assert.Equal(Category.PackageCaches, rule.Category);
        Assert.Equal(Risk.Rebuilds, rule.Risk);
        Assert.Equal(25, rule.MinSizeMB);
        Assert.Equal(["Thing"], rule.Blockers);
        Assert.Equal("paths", rule.Detector.Kind);
        var options = Assert.IsType<PathsDetector.Options>(rule.Detector.Options);
        Assert.Equal("LocalAppData", Assert.Single(options.Paths).Root);
        Assert.Equal(["Thing", "cache"], options.Paths[0].Segments);
        Assert.Equal(CleanActionKind.Command, rule.Actions[0].Kind);
        Assert.Equal(["thing", "clean"], rule.Actions[0].Command);
        Assert.Equal("{{size}} of it.", rule.Explain.Why);
        Assert.Equal("test.yml", rule.Pack);
    }

    [Fact]
    public void Unknown_detector_kind_names_the_known_ones_and_the_line()
    {
        RulePack pack = TestSchema.Parse(TestSchema.Rule(detector: "kind: pathz\n      paths: ['{LocalAppData}\\x']"));

        RuleError error = Assert.Single(pack.Errors);
        Assert.Contains("unknown detector kind \"pathz\"", error.Message, StringComparison.Ordinal);
        Assert.Contains("orphanedAppData", error.Message, StringComparison.Ordinal);
        Assert.Equal("thing-cache", error.RuleId);
        Assert.Equal(8, error.Line);
        Assert.Empty(pack.Rules);
    }

    [Fact]
    public void Missing_explain_fields_are_each_reported()
    {
        RulePack pack = TestSchema.Parse(TestSchema.Rule(explain: "what: \"Only this.\""));

        Assert.False(pack.IsValid);
        Assert.Contains(pack.Errors, e => e.Message.Contains("missing why", StringComparison.Ordinal));
        Assert.Contains(pack.Errors, e => e.Message.Contains("missing ifDeleted", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("'{Nowhere}\\x'", "unknown root {Nowhere}")]
    [InlineData("'C:\\Users\\Dev\\x'", "must start with a named root")]
    [InlineData("'{LocalAppData}\\..\\x'", "is not allowed in a rule path")]
    [InlineData("'{LocalAppData}\\**\\x'", "is not allowed in a rule path")]
    [InlineData("'{LocalAppData}\\[ab'", "without a matching ]")]
    [InlineData("'{{LocalAppData}}\\x'", "for explanations")]
    public void Bad_paths_are_rejected(string path, string expected)
    {
        RulePack pack = TestSchema.Parse(TestSchema.Rule(detector: $"kind: paths\n      paths: [{path}]"));

        Assert.Contains(pack.Errors, e => e.Message.Contains(expected, StringComparison.Ordinal));
    }

    [Fact]
    public void Root_names_are_case_insensitive_and_tilde_is_the_profile()
    {
        RulePack pack = TestSchema.Parse(TestSchema.Rule(detector: "kind: paths\n      paths: ['{localappdata}\\a', '~\\.npm\\b', '{NPMCACHE}\\_cacache']"));

        Assert.Empty(pack.Errors);
        var options = (PathsDetector.Options)pack.Rules[0].Detector.Options;
        Assert.Equal(["LocalAppData", "Profile", "npmCache"], options.Paths.Select(p => p.Root));
    }

    [Theory]
    [InlineData("pathz: 1", "unknown key \"pathz\" in detector paths")]
    [InlineData("olderThanDays: soon", "olderThanDays should be a whole number")]
    [InlineData("groupEach: maybe", "groupEach should be true or false")]
    public void Unknown_and_mistyped_detector_options_are_reported(string option, string expected)
    {
        RulePack pack = TestSchema.Parse(TestSchema.Rule(detector: $"kind: paths\n      paths: ['{{Temp}}\\x']\n      {option}"));

        Assert.Contains(pack.Errors, e => e.Message.Contains(expected, StringComparison.Ordinal));
    }

    [Fact]
    public void Unknown_top_level_keys_categories_and_risks_are_reported()
    {
        string yaml = TestSchema.Rule(extra: "colour: blue").Replace("packageCaches", "packageCache", StringComparison.Ordinal).Replace("risk: rebuilds", "risk: harmless", StringComparison.Ordinal);

        RulePack pack = TestSchema.Parse(yaml);

        Assert.Contains(pack.Errors, e => e.Message.Contains("unknown key \"colour\"", StringComparison.Ordinal));
        Assert.Contains(pack.Errors, e => e.Message.Contains("unknown category \"packageCache\"", StringComparison.Ordinal));
        Assert.Contains(pack.Errors, e => e.Message.Contains("unknown risk \"harmless\"", StringComparison.Ordinal));
    }

    [Fact]
    public void Delete_is_only_allowed_for_rebuilds_and_commands_need_a_command()
    {
        RulePack pack = TestSchema.Parse(TestSchema.Rule(risk: "leftover", actions: "- kind: delete\n      - kind: command"));

        Assert.Contains(pack.Errors, e => e.Message.Contains("delete is only for risk: rebuilds", StringComparison.Ordinal));
        Assert.Contains(pack.Errors, e => e.Message.Contains("needs a command list", StringComparison.Ordinal));
    }

    [Fact]
    public void A_pack_without_rules_or_with_a_duplicate_id_is_invalid()
    {
        Assert.Contains(TestSchema.Parse("other: 1").Errors, e => e.Message.Contains("missing rules", StringComparison.Ordinal));
        string rule = TestSchema.Rule();
        string twice = rule + rule["rules:".Length..];
        Assert.Contains(TestSchema.Parse(twice).Errors, e => e.Message.Contains("used twice", StringComparison.Ordinal));
    }

    [Fact]
    public void Invalid_yaml_reports_the_position()
    {
        RulePack pack = TestSchema.Parse("rules:\n  - id: [unclosed\n");

        RuleError error = Assert.Single(pack.Errors);
        Assert.Contains("not valid YAML", error.Message, StringComparison.Ordinal);
        Assert.True(error.Line > 0);
    }

    [Fact]
    public void Versioned_siblings_needs_a_version_group()
    {
        RulePack pack = TestSchema.Parse(TestSchema.Rule(detector: "kind: versionedSiblings\n      parents: ['{RoamingAppData}\\JetBrains']\n      pattern: \"^(?<key>[A-Za-z]+)$\""));

        Assert.Contains(pack.Errors, e => e.Message.Contains("(?<version>", StringComparison.Ordinal));
    }

    [Fact]
    public void Stale_projects_only_accepts_known_artifact_folders()
    {
        RulePack pack = TestSchema.Parse(TestSchema.Rule(detector: "kind: staleProjectArtifacts\n      roots: ['~\\src']\n      names: [\"node_modules\", \"src\"]"));

        Assert.Contains(pack.Errors, e => e.Message.Contains("\"src\" is not a known artifact folder", StringComparison.Ordinal));
    }

    [Fact]
    public void Leftover_paths_must_be_in_app_data()
    {
        string detector = "kind: orphanedAppData\n      knownApps:\n        - name: Thing\n          paths: ['{Downloads}\\Thing', '{RoamingAppData}']";
        RulePack pack = TestSchema.Parse(TestSchema.Rule(detector: detector, risk: "leftover", actions: "- kind: trash"));

        Assert.Equal(2, pack.Errors.Count(e => e.Message.Contains("leftover paths must be inside AppData", StringComparison.Ordinal)));
    }

    [Fact]
    public void Every_bundled_pack_is_valid()
    {
        var engine = TestSchema.Engine();
        var loader = new RuleLoader(engine.CreateSchema());
        var packs = engine.BundledPacks();

        Assert.NotEmpty(packs);
        foreach (RulePackText text in packs)
        {
            RulePack pack = loader.Parse(text);
            Assert.True(pack.IsValid, $"{text.Name}: {string.Join("; ", pack.Errors)}");
        }

        // Packs are loaded in file-name order across modules: file-name order is claim order.
        RuleSet set = engine.LoadRules(userDirectory: string.Empty);
        Assert.Empty(set.Errors);
        Assert.Equal(
        [
            "npm-cache", "pip-cache", "gradle-caches",
            "npx-cache", "pnpm-store", "yarn-cache", "uv-cache", "nuget-global-packages", "nuget-other-caches", "gradle-wrappers",
            "gradle-daemons", "maven-repository", "cargo-cache", "go-module-cache", "go-build-cache", "composer-cache",
            "chocolatey-cache", "scoop-cache", "winget-downloads",
            // P14: 12-more-caches
            "bun-cache", "corepack-cache", "deno-cache", "prisma-engines", "poetry-cache", "pdm-cache", "pipx-cache", "conda-package-cache",
            "pre-commit-cache", "ruby-gem-caches", "dart-pub-cache", "zig-cache", "bazel-cache", "terraform-plugin-cache", "kube-cache",
            "docker-build-cache", "docker-images", "docker-containers", "docker-volumes", "wsl-disks", "docker-disk",
            "temp-old-files",
            "crash-dumps", "error-reports-user", "error-reports-machine", "thumbnail-cache", "shader-caches", "windows-update-cleanup", "recycle-bin",
            "chrome-cache", "edge-cache", "brave-cache", "chrome-ai-model", "edge-ai-model", "chrome-profiles", "edge-profiles",
            "huggingface-models", "torch-hub", "whisper-models", "ollama-models", "lm-studio-models",
            "nuget-http-cache",
            "dotnet-sdks", "dotnet-sdks-user", "dotnet-runtimes", "dotnet-workload-packs", "vs-component-model-cache", "vs-old-instances",
            "vs-package-cache", "resharper-caches",
            "android-system-images", "android-build-tools", "android-platforms", "android-ndk", "android-emulator-snapshots",
            "android-studio-old", "android-studio-caches",
            "android-emulators", "android-cache", // P14
            "kotlin-native-old", "old-jdks-user", "old-jdks-machine", "nvm-old-node", "fnm-old-node", "volta-old-node", "pyenv-old-python", "rustup-toolchains", "windows-sdks",
            "jetbrains-old",
            "editor-extensions", "vscode-caches", "cursor-caches", "windsurf-caches", "jetbrains-caches",
            "vscode-insiders-caches", "antigravity-caches", "kiro-caches", "trae-caches", "void-caches", "claude-desktop-caches",
            "vscode-workspaces-missing", "vscode-workspaces-idle", "vscode-insiders-workspaces-missing", "vscode-insiders-workspaces-idle",
            "cursor-workspaces-missing", "cursor-workspaces-idle", "windsurf-workspaces-missing", "windsurf-workspaces-idle",
            "antigravity-workspaces-missing", "antigravity-workspaces-idle", "kiro-workspaces-missing", "kiro-workspaces-idle",
            "trae-workspaces-missing", "trae-workspaces-idle", "void-workspaces-missing", "void-workspaces-idle",
            "antigravity-conversations-missing", "antigravity-conversations-idle", // P15
            "cursor-global-state", "antigravity-global-state",
            // P14: 64-ai-tools
            "claude-code-old-versions", "cursor-agent-old-versions", "cursor-agent-worker-old-versions", "copilot-cli-old-versions",
            "codex-runtimes", "codex-staging", "codex-crash-reports", "playwright-mcp-caches", "chrome-devtools-mcp-caches",
            "antigravity-browser-caches", "puppeteer-browsers",
            "old-installers", "old-disk-images", "large-old-files",
            "postman-caches", "insomnia-caches", "mongodb-compass-caches", "github-desktop-caches", // P14: 66-dev-app-caches
            "claude-code-history-missing", "claude-code-history-idle", "agent-worktrees", "claude-desktop-vm", // P15
            "stale-project-artifacts",
            "dev-tool-logs", // P14: 85-logs
            "orphaned-app-data",
            "orphaned-program-data", "orphaned-scheduled-tasks", "orphaned-startup-entries",
        ],
            set.Rules.Select(r => r.Id));
    }

    [Fact]
    public void Turning_off_the_packs_module_leaves_the_first_eight_rules_and_no_errors()
    {
        var engine = TestSchema.Engine(Core.Modules.FeatureFlags.Default.With("-module:packs"));

        RuleSet set = engine.LoadRules(userDirectory: string.Empty);

        Assert.Empty(set.Errors);
        Assert.Contains("module:packs", engine.Disabled);
        Assert.Equal(
            ["npm-cache", "pip-cache", "gradle-caches", "temp-old-files", "nuget-http-cache", "jetbrains-old", "stale-project-artifacts", "orphaned-app-data"],
            set.Rules.Select(r => r.Id));
    }
}
