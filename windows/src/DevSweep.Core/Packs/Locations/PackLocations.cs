using System.Text.RegularExpressions;
using DevSweep.Core.Locations;

namespace DevSweep.Core.Packs.Locations;

/// <summary>The named roots the Windows packs add (each in the tool's own order of precedence).</summary>
public static partial class PackLocations
{
    public static IReadOnlyList<ILocationResolver> All() =>
    [
        new Simple("Windows", "the Windows folder", t => t.Variable("SystemRoot") ?? t.Variable("windir")),
        new Simple("androidAvd", "Android emulators (AVDs)", t => t.Variable("ANDROID_AVD_HOME")
            ?? t.Variable("ANDROID_USER_HOME", "avd")
            ?? t.Variable("ANDROID_SDK_HOME", ".android", "avd")
            ?? t.Default("Profile", ".android", "avd")),
        new Simple("goBuildCache", "Go build cache", t =>
        {
            string? envFile = t.Environment.GetVariable("GOENV") ?? t.Under("RoamingAppData", "go", "env");
            return t.Variable("GOCACHE")
                ?? t.Config(envFile, "GOCACHE", text => ConfigText.KeyValue(text, "GOCACHE"))
                ?? t.Default("LocalAppData", "go-build");
        }),
        new Simple("composerCache", "Composer cache", t => t.Variable("COMPOSER_CACHE_DIR") ?? t.Default("LocalAppData", "Composer")),
        new Simple("chocolateyCache", "Chocolatey download cache", t => t.Config(t.Under("chocolatey", "config", "chocolatey.config"), "cacheLocation", ChocolateyCacheLocation)
            ?? t.Default("Temp", "chocolatey")),
        new Simple("rustupHome", "rustup home", t => t.Variable("RUSTUP_HOME") ?? t.Default("Profile", ".rustup")),
        new Simple("nvmHome", "nvm for Windows", t => t.Variable("NVM_HOME") ?? t.Default("RoamingAppData", "nvm")),
        new Simple("nvmSymlink", "nvm for Windows' active Node link", t => t.Variable("NVM_SYMLINK") ?? t.Default("ProgramFiles", "nodejs")),
        new Simple("fnmDir", "fnm", t => t.Variable("FNM_DIR") ?? t.Default("RoamingAppData", "fnm")),
        new Simple("voltaHome", "Volta", t => t.Variable("VOLTA_HOME") ?? t.Default("LocalAppData", "Volta")),
        new Simple("pyenvRoot", "pyenv-win", t => t.Variable("PYENV_ROOT") ?? t.Variable("PYENV") ?? t.Default("Profile", ".pyenv", "pyenv-win")),
        new Simple("ollamaModels", "Ollama models", t => t.Variable("OLLAMA_MODELS") ?? t.Default("Profile", ".ollama", "models")),
        new Simple("torchHome", "PyTorch cache", t => t.Variable("TORCH_HOME") ?? t.Variable("XDG_CACHE_HOME", "torch") ?? t.Default("Profile", ".cache", "torch")),

        // P14 (Mac 12-more-caches, 64-ai-tools, 40-android).
        new Simple("bunCache", "Bun package cache", t => t.Variable("BUN_INSTALL_CACHE_DIR")
            ?? t.Variable("BUN_INSTALL", "install", "cache")
            ?? t.Default("Profile", ".bun", "install", "cache")),
        new Simple("corepackHome", "Corepack cache", t => t.Variable("COREPACK_HOME") ?? t.Default("LocalAppData", "node", "corepack")),
        new Simple("denoDir", "Deno cache", t => t.Variable("DENO_DIR") ?? t.Default("LocalAppData", "deno")),
        new Simple("poetryCache", "Poetry cache", t => t.Variable("POETRY_CACHE_DIR") ?? t.Default("LocalAppData", "pypoetry", "Cache")),
        new Simple("pdmCache", "PDM cache", t => t.Variable("PDM_CACHE_DIR") ?? t.Default("LocalAppData", "pdm", "pdm", "Cache")),
        new Simple("pipxHome", "pipx", t => t.Variable("PIPX_HOME") ?? t.Default("Profile", "pipx")),
        new Simple("condaPkgs", "conda package cache (CONDA_PKGS_DIRS)", CondaPackages),
        new Simple("preCommitHome", "pre-commit cache", t => t.Variable("PRE_COMMIT_HOME")
            ?? t.Variable("XDG_CACHE_HOME", "pre-commit")
            ?? t.Default("Profile", ".cache", "pre-commit")),
        new Simple("pubCache", "Dart and Flutter package cache", t => t.Variable("PUB_CACHE") ?? t.Default("LocalAppData", "Pub", "Cache")),
        new Simple("zigCache", "Zig global cache", t => t.Variable("ZIG_GLOBAL_CACHE_DIR") ?? t.Default("LocalAppData", "zig")),
        new Simple("bazeliskHome", "Bazelisk downloads", t => t.Variable("BAZELISK_HOME") ?? t.Default("LocalAppData", "bazelisk")),
        new Simple("terraformPluginCache", "Terraform provider cache", t => t.Variable("TF_PLUGIN_CACHE_DIR") ?? t.Default("RoamingAppData", "terraform.d", "plugin-cache")),
        new Simple("codexHome", "Codex home", t => t.Variable("CODEX_HOME") ?? t.Default("Profile", ".codex")),
        new Simple("puppeteerCache", "Puppeteer browsers", t => t.Variable("PUPPETEER_CACHE_DIR") ?? t.Default("Profile", ".cache", "puppeteer")),
        new Simple("androidUserHome", "Android user folder", t => t.Variable("ANDROID_USER_HOME")
            ?? t.Variable("ANDROID_SDK_HOME", ".android")
            ?? t.Default("Profile", ".android")),
    ];

    /// <summary>
    /// The first folder in <c>CONDA_PKGS_DIRS</c> (a list separated by <c>;</c> or <c>,</c>). Only an explicit setting:
    /// the default package caches are listed by the rule itself, one per installer.
    /// </summary>
    internal static ResolvedLocation? CondaPackages(ResolutionTrail trail)
    {
        ArgumentNullException.ThrowIfNull(trail);
        string? value = trail.Environment.GetVariable("CONDA_PKGS_DIRS");
        if (value is null)
        {
            trail.Looked("CONDA_PKGS_DIRS not set");
            return null;
        }

        string? first = value.Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(v => v.Trim('"'))
            .FirstOrDefault(Path.IsPathFullyQualified);
        if (first is null)
        {
            trail.Looked("CONDA_PKGS_DIRS has no full path");
            return null;
        }

        return trail.Found(first, LocationSource.Environment, "CONDA_PKGS_DIRS");
    }

    /// <summary><c>&lt;add key="cacheLocation" value="..." /&gt;</c> in chocolatey.config (empty means the default).</summary>
    internal static string? ChocolateyCacheLocation(string text)
    {
        Match match = CacheLocation().Match(text);
        return match.Success && match.Groups["v"].Value.Trim().Length > 0 ? match.Groups["v"].Value.Trim() : null;
    }

    [GeneratedRegex("<add\\s+key=\"cacheLocation\"\\s+value=\"(?<v>[^\"]*)\"", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CacheLocation();

    private sealed class Simple(string name, string description, Func<ResolutionTrail, ResolvedLocation?> resolve) : LocationResolver
    {
        public override string Name => name;

        public override string Description => description;

        protected override ResolvedLocation? Resolve(ResolutionTrail trail) => resolve(trail);
    }
}
