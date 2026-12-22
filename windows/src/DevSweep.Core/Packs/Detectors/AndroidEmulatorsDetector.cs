using System.Globalization;
using DevSweep.Core.Cleaning;
using DevSweep.Core.Detectors;
using DevSweep.Core.Locations;
using DevSweep.Core.Rules;

namespace DevSweep.Core.Packs.Detectors;

/// <summary>
/// <c>kind: androidEmulators</c> (Mac <c>androidEmulators</c>). One item per emulator nobody has started in
/// <c>unusedDays</c>, judged by the newest file in its folder: the emulator writes to its disks and snapshots every
/// time it runs. An item is the <c>NAME.avd</c> folder plus the <c>NAME.ini</c> that points Device Manager at it.
/// A folder holding <c>*.lock</c> entries belongs to a running emulator and is left alone.
/// <list type="bullet">
/// <item><c>paths</c>: emulator folders (<c>{androidAvd}</c>);</item>
/// <item><c>unusedDays</c>: days since last use (default 60).</item>
/// </list>
/// </summary>
public sealed class AndroidEmulatorsDetector : Detector<AndroidEmulatorsDetector.Options>
{
    public override string Kind => "androidEmulators";

    /// <summary>The name Device Manager shows (<c>avd.ini.displayname</c>), or the folder name with spaces.</summary>
    public static string DisplayName(string name, string? config)
    {
        ArgumentNullException.ThrowIfNull(name);
        return Value(config, "avd.ini.displayname") is { Length: > 0 } shown ? shown : name.Replace('_', ' ');
    }

    /// <summary>The API level of the emulator's system image ("API 34"), from <c>image.sysdir.1</c>; null when absent.</summary>
    public static string? ApiLevel(string? config)
        => Value(config, "image.sysdir.1")?.Replace('\\', '/').Split('/')
            .FirstOrDefault(p => p.StartsWith("android-", StringComparison.OrdinalIgnoreCase)) is { } level
            ? "API " + level["android-".Length..]
            : null;

    /// <summary>How long ago, in words ("3 months ago").</summary>
    public static string Ago(TimeSpan span)
    {
        int days = (int)span.TotalDays;
        return days switch
        {
            < 1 => "today",
            1 => "yesterday",
            < 14 => string.Create(CultureInfo.InvariantCulture, $"{days} days ago"),
            < 60 => string.Create(CultureInfo.InvariantCulture, $"{days / 7} weeks ago"),
            < 365 => string.Create(CultureInfo.InvariantCulture, $"{days / 30} months ago"),
            < 730 => "a year ago",
            _ => string.Create(CultureInfo.InvariantCulture, $"{days / 365} years ago"),
        };
    }

    protected override Options? BindOptions(OptionReader options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return new Options(options.Paths("paths", required: true), options.Number("unusedDays", 1, 3650) ?? 60);
    }

    protected override IReadOnlyList<Candidate> Detect(DetectorRun run, Options options)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(options);
        DateTime now = run.Context.Now.UtcDateTime;
        DateTime cutoff = now.AddDays(-options.UnusedDays);
        var candidates = new List<Candidate>();
        foreach (PathTemplate template in options.Paths)
        {
            PathExpansion expansion = run.Expand(template);
            foreach (ProbeEntry home in expansion.Matches.Where(m => m.CanEnter))
            {
                ProbeListing listing = FileProbe.List(home.Path);
                Dictionary<string, string> iniFor = IniFiles(run, listing);
                foreach (ProbeEntry avd in listing.Entries.Where(e => e.CanEnter && e.Name.EndsWith(".avd", StringComparison.OrdinalIgnoreCase)))
                {
                    run.ThrowIfCancelled();
                    if (FileProbe.List(avd.Path).Entries.Any(e => e.Name.EndsWith(".lock", StringComparison.OrdinalIgnoreCase)))
                    {
                        run.Note($"{avd.Path}: the emulator is running (it holds lock files), so it is left alone");
                        continue;
                    }

                    DateTime? newest = ItemAge.Newest(avd, run, maxEntries: 50_000);
                    if (newest is not { } last)
                    {
                        run.Note($"{avd.Path}: when it was last used can't be read completely, so it is left alone");
                        continue;
                    }

                    if (last >= cutoff)
                    {
                        continue;
                    }

                    candidates.Add(ToCandidate(run, avd, last, now, iniFor, home.Path, expansion.Root.Describe()));
                }
            }
        }

        return candidates;
    }

    /// <summary>Each <c>NAME.ini</c> by the folder its <c>path=</c> names (usually <c>NAME.avd</c> next to it).</summary>
    private static Dictionary<string, string> IniFiles(DetectorRun run, ProbeListing listing)
    {
        var iniFor = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (ProbeEntry ini in listing.Entries.Where(e => !e.IsDirectory && e.Name.EndsWith(".ini", StringComparison.OrdinalIgnoreCase)))
        {
            if (Value(run.Context.Locations.Environment.ReadAllText(ini.Path), "path") is { Length: > 0 } target && Path.IsPathFullyQualified(target))
            {
                iniFor.TryAdd(Path.TrimEndingDirectorySeparator(target), ini.Path);
            }
        }

        return iniFor;
    }

    private static Candidate ToCandidate(DetectorRun run, ProbeEntry avd, DateTime last, DateTime now, Dictionary<string, string> iniFor, string home, string where)
    {
        string name = avd.Name[..^4];
        string? ini = iniFor.TryGetValue(Path.TrimEndingDirectorySeparator(avd.Path), out string? pointing) ? pointing
            : File.Exists(Path.Join(home, name + ".ini")) ? Path.Join(home, name + ".ini")
            : null;
        string? config = run.Context.Locations.Environment.ReadAllText(Path.Join(avd.Path, "config.ini"));
        string display = DisplayName(name, config);
        int days = (int)(now - last).TotalDays;
        string ago = Ago(now - last);
        var checks = new List<Check>
        {
            Check.Passed(where),
            Check.Passed(string.Create(CultureInfo.InvariantCulture, $"Not started for {days} days (the newest file in it is from {last:yyyy-MM-dd})")),
            Check.Passed("It isn't running (no lock files in its folder)"),
        };
        if (ApiLevel(config) is { } level)
        {
            checks.Add(Check.Passed($"Its system image ({level}) stays installed"));
        }

        checks.Add(Check.Passed(ini is null ? "It has no .ini file next to it" : $"{Path.GetFileName(ini)}, which lists it in Device Manager, goes with it"));
        return new Candidate
        {
            Key = name,
            Paths = ini is null ? [avd.Path] : [avd.Path, ini],
            Title = $"Android emulator {display}",
            Subtitle = $"Last used {ago}",
            Facts = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["name"] = display,
                ["ago"] = ago,
                ["days"] = days.ToString(CultureInfo.InvariantCulture),
            },
            Checks = checks,
        };
    }

    private static string? Value(string? text, string key)
    {
        if (text is null)
        {
            return null;
        }

        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim();
            int eq = line.IndexOf('=', StringComparison.Ordinal);
            if (eq > 0 && line[..eq].Trim().Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                return line[(eq + 1)..].Trim();
            }
        }

        return null;
    }

    /// <summary>Bound options of an <c>androidEmulators</c> rule.</summary>
    public sealed record Options(IReadOnlyList<PathTemplate> Paths, int UnusedDays);
}
