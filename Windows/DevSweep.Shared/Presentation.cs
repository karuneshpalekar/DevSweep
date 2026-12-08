namespace DevSweep;

/// <summary>How a risk level reads in the app: the same words as on the Mac.</summary>
public sealed record RiskInfo(string Key, string Title, string Summary, int Order)
{
    public static readonly IReadOnlyList<RiskInfo> All = new[]
    {
        new RiskInfo("rebuilds", "Rebuilds itself", "Comes back on its own when a tool needs it.", 0),
        new RiskInfo("oldVersion", "Old version", "A newer version is installed or nothing uses it.", 1),
        new RiskInfo("leftover", "Leftover from a removed app", "The app that made it is gone.", 2),
        new RiskInfo("holdsData", "Holds your data", "May contain your own data. Back up first.", 3),
        new RiskInfo("needsAdmin", "Needs admin", "Lives outside your user folder and needs an administrator.", 4),
    };

    public static RiskInfo Of(string key) =>
        All.FirstOrDefault(r => r.Key == key) ?? new RiskInfo(key, key, "", 9);
}

/// <summary>Sizes as Windows Explorer's neighbours on the Mac show them: 1 KB = 1,000 bytes.</summary>
public static class Sizes
{
    public static string Format(long bytes)
    {
        string[] units = { "KB", "MB", "GB", "TB" };
        double value = bytes / 1000.0;
        int unit = 0;
        while (value >= 1000 && unit < units.Length - 1) { value /= 1000; unit++; }
        string number = value >= 100 || unit == 0 ? value.ToString("0") : value.ToString("0.#");
        return $"{number} {units[unit]}";
    }
}
