using System.Net.Http.Headers;
using System.Text.Json;

namespace DevSweep;

/// <summary>
/// Asks GitHub for the newest DevSweep release and whether it has a Windows
/// download. Only reads; installing is up to the user.
/// </summary>
public static class Updates
{
    public sealed record Release(string Version, string PageUrl, string? WindowsDownload);

    /// <summary>"v1.2.3" or "1.2" as numbers; pre-release suffixes are ignored.</summary>
    public static int[] Parse(string version)
    {
        var v = version.Trim().TrimStart('v', 'V');
        var cut = v.IndexOfAny(new[] { '-', '+' });
        if (cut >= 0) v = v[..cut];
        return v.Split('.').Select(p => int.TryParse(p, out var n) ? n : 0).ToArray();
    }

    public static bool IsNewer(string candidate, string current)
    {
        int[] a = Parse(candidate), b = Parse(current);
        for (int i = 0; i < Math.Max(a.Length, b.Length); i++)
        {
            int x = i < a.Length ? a[i] : 0, y = i < b.Length ? b[i] : 0;
            if (x != y) return x > y;
        }
        return false;
    }

    /// <summary>Reads GitHub's "latest release" answer.</summary>
    public static Release? ParseRelease(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (!root.TryGetProperty("tag_name", out var tag)) return null;
        // A release carries the installer, the app zip and the command-line
        // zip. Offer the installer, else the app zip, else any Windows file.
        string? download = null;
        int best = int.MaxValue;
        if (root.TryGetProperty("assets", out var assets))
            foreach (var a in assets.EnumerateArray())
            {
                var name = a.GetProperty("name").GetString() ?? "";
                if (!name.Contains("windows", StringComparison.OrdinalIgnoreCase)) continue;
                int rank = name.EndsWith("-setup.exe", StringComparison.OrdinalIgnoreCase) ? 0
                         : name.StartsWith("DevSweep-", StringComparison.Ordinal) && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? 1
                         : name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? 2
                         : int.MaxValue;
                if (rank < best) { best = rank; download = a.GetProperty("browser_download_url").GetString(); }
            }
        return new Release(tag.GetString() ?? "", root.GetProperty("html_url").GetString() ?? "", download);
    }

    public static async Task<Release?> LatestAsync(HttpClient? http = null)
    {
        var client = http ?? new HttpClient();
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("DevSweep-Windows", "1"));
        var json = await client.GetStringAsync("https://api.github.com/repos/karuneshpalekar/DevSweep/releases/latest");
        return ParseRelease(json);
    }
}
