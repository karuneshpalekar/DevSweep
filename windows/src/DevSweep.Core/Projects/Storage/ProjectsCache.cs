using System.Text.Json.Serialization;
using DevSweep.Core.Projects.Discovery;
using DevSweep.Core.Projects.GitHub;

namespace DevSweep.Core.Projects.Storage;

/// <summary>A project folder's size as last measured, and what the folder looked like then.</summary>
public sealed record CachedSize
{
    public long Bytes { get; init; }

    /// <summary>False when the measurement ran out of time ("at least").</summary>
    public bool Complete { get; init; }

    /// <summary><see cref="CloneInspector.SizeStamp"/> when it was measured: a different stamp means the folder changed.</summary>
    public DateTime Stamp { get; init; }

    public DateTimeOffset MeasuredAt { get; init; }
}

/// <summary>
/// The last Projects list and the measured sizes (<c>%LOCALAPPDATA%\DevSweep\projects-cache.json</c>), so Projects opens instantly
/// with what it knew last time while it checks again, and unchanged folders are not walked again. Only a cache: losing it costs time,
/// never data, and a project removed since is never shown as present (its folder is looked at before the list is shown).
/// </summary>
public sealed record ProjectsCache
{
    /// <summary>When the list was saved; default when there is none.</summary>
    public DateTimeOffset Date { get; init; }

    public List<Project> Projects { get; init; } = [];

    /// <summary>GitHub's repositories as last listed (shown until GitHub answers again).</summary>
    public List<RemoteRepo> Remote { get; init; } = [];

    public GitHubAccounts? Accounts { get; init; }

    public FinderResult? Search { get; init; }

    public List<WslDistro> Wsl { get; init; } = [];

    /// <summary>Sizes by folder (case-insensitive).</summary>
    public Dictionary<string, CachedSize> Sizes { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    public bool HasList => Date != default;

    /// <summary>Fills what an older or hand-edited file left out (source-generated JSON leaves missing collections null).</summary>
    public ProjectsCache Normalised() => this with
    {
        Projects = (Projects ?? []).Where(p => p is not null).ToList(),
        Remote = (Remote ?? []).Where(r => r is not null).ToList(),
        Wsl = Wsl ?? [],
        Sizes = new Dictionary<string, CachedSize>((Sizes ?? []).Where(p => p.Value is not null), StringComparer.OrdinalIgnoreCase),
    };
}

/// <summary>Source-generated JSON for the cache: computed properties are not written.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    IgnoreReadOnlyProperties = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(ProjectsCache))]
public sealed partial class ProjectsCacheJsonContext : JsonSerializerContext;
