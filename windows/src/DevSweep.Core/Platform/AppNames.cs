namespace DevSweep.Core.Platform;

/// <summary>The name people know an app by, from the process name a rule lists: "msedge" is "Microsoft Edge".</summary>
public static class AppNames
{
    private static readonly Dictionary<string, string> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        ["chrome"] = "Chrome",
        ["msedge"] = "Microsoft Edge",
        ["brave"] = "Brave",
        ["firefox"] = "Firefox",
        ["Code"] = "Visual Studio Code",
        ["Code - Insiders"] = "Visual Studio Code Insiders",
        ["devenv"] = "Visual Studio",
        ["claude"] = "Claude",
        ["codex"] = "Codex",
        ["GitHubDesktop"] = "GitHub Desktop",
        ["MongoDBCompass"] = "MongoDB Compass",
        ["ollama"] = "Ollama",
        ["ollama app"] = "Ollama",
        ["emulator"] = "the Android emulator",
        ["qemu-system-x86_64"] = "the Android emulator",
        ["qemu-system-aarch64"] = "the Android emulator",
        ["studio64"] = "Android Studio",
        ["idea64"] = "IntelliJ IDEA",
        ["pycharm64"] = "PyCharm",
        ["webstorm64"] = "WebStorm",
        ["phpstorm64"] = "PhpStorm",
        ["rider64"] = "Rider",
        ["clion64"] = "CLion",
        ["goland64"] = "GoLand",
        ["rubymine64"] = "RubyMine",
        ["rustrover64"] = "RustRover",
        ["datagrip64"] = "DataGrip",
        ["dataspell64"] = "DataSpell",
        ["aqua64"] = "Aqua",
        ["conda"] = "conda",
        ["mamba"] = "mamba",
        ["micromamba"] = "micromamba",
    };

    /// <summary>The friendly name; an unknown process keeps its own name, without ".exe" and with a capital.</summary>
    public static string Friendly(string processName)
    {
        ArgumentNullException.ThrowIfNull(processName);
        string bare = processName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? processName[..^4] : processName;
        if (Known.TryGetValue(bare, out string? name))
        {
            return name;
        }

        return bare.Length == 0 ? bare : char.ToUpperInvariant(bare[0]) + bare[1..];
    }

    /// <summary>"Chrome and Microsoft Edge", without repeating a name two processes share.</summary>
    public static string Join(IEnumerable<string> processNames)
        => string.Join(", ", processNames.Select(Friendly).Distinct(StringComparer.Ordinal));
}
