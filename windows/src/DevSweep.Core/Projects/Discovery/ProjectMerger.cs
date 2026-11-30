using DevSweep.Core.Projects.Storage;

namespace DevSweep.Core.Projects.Discovery;

/// <summary>
/// Joins what is on GitHub with what is on disk (the Mac <c>ProjectScanner.merge</c>): one
/// list of repositories on GitHub, clones matched to them by their <c>origin</c>
/// (case-insensitively, wherever the folder is), clones from owners nobody here is signed in
/// as, folders with no GitHub origin, and repositories removed earlier, which stay listed so
/// they can be downloaded again. On-disk projects first, most recently used first.
/// </summary>
public static class ProjectMerger
{
    public static IReadOnlyList<Project> Merge(IEnumerable<LocalClone> local, IEnumerable<RemoteRepo> remote, ProjectsState state)
    {
        ArgumentNullException.ThrowIfNull(local);
        ArgumentNullException.ThrowIfNull(remote);
        ArgumentNullException.ThrowIfNull(state);
        var projects = new Dictionary<string, Project>(StringComparer.OrdinalIgnoreCase);
        foreach (RemoteRepo r in remote)
        {
            projects[r.NameWithOwner] = new Project
            {
                Id = r.NameWithOwner,
                Name = r.Name,
                NameWithOwner = r.NameWithOwner,
                Owner = r.Owner,
                Description = r.Description,
                IsPrivate = r.IsPrivate,
                OnGitHub = true,
                Account = r.Account,
                LastActivity = r.PushedAt,
                RemoteKB = r.DiskUsageKB,
            };
        }

        var knownOnly = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (KnownRepo k in state.Known)
        {
            string[] parts = k.NameWithOwner.Split('/');
            if (parts.Length != 2 || projects.ContainsKey(k.NameWithOwner))
            {
                continue;
            }

            projects[k.NameWithOwner] = new Project
            {
                Id = k.NameWithOwner,
                Name = parts[1],
                NameWithOwner = k.NameWithOwner,
                Owner = parts[0],
                IsPrivate = k.IsPrivate,
                OnGitHub = true,
                Account = k.Account,
                RemoteKB = k.RemoteKB ?? 0,
            };
            knownOnly.Add(k.NameWithOwner);
        }

        foreach (LocalClone c in local)
        {
            if (c.Slug is { } slug)
            {
                if (projects.TryGetValue(slug, out Project? existing))
                {
                    projects[slug] = Attach(existing, c);
                }
                else
                {
                    // A clone from an organisation or account nobody here is signed in as.
                    string[] parts = slug.Split('/');
                    projects[slug] = Attach(new Project { Id = slug, Name = parts[1], NameWithOwner = slug, Owner = parts[0], OnGitHub = true }, c);
                }
            }
            else
            {
                string name = Path.GetFileName(c.Path);
                string id = "local:" + c.Path;
                projects[id] = Attach(new Project { Id = id, Name = name, NameWithOwner = name, OnGitHub = false }, c);
            }
        }

        // A repository that moved to another owner leaves its old name in the remembered list.
        // If a clone with the same repository name is on this PC, the old entry is not a second project.
        HashSet<string> onDiskNames = projects.Values.Where(p => p.OnDisk).Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (string k in knownOnly)
        {
            if (projects.TryGetValue(k, out Project? p) && !p.OnDisk && onDiskNames.Contains(p.Name))
            {
                projects.Remove(k);
            }
        }

        return projects.Values
            .Select(p => p with
            {
                LastOpened = Lookup(state.LastOpened, p.NameWithOwner),
                Strategy = state.Strategies.FirstOrDefault(s => s.Key.Equals(p.NameWithOwner, StringComparison.OrdinalIgnoreCase)) is { Key: not null } s ? s.Value : null,
            })
            .OrderBy(p => p.OnDisk ? 0 : 1)
            .ThenByDescending(p => p.LastUsed ?? DateTimeOffset.MinValue)
            .ThenBy(p => p.NameWithOwner, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Takes projects off this PC in the list straight away (the Mac <c>markRemoved</c>): a repository on GitHub stays, with no folder
    /// (so it shows Download); a folder that was only on this PC leaves the list.
    /// </summary>
    public static IReadOnlyList<Project> MarkRemoved(IReadOnlyList<Project> projects, IEnumerable<string> ids)
    {
        ArgumentNullException.ThrowIfNull(projects);
        ArgumentNullException.ThrowIfNull(ids);
        var gone = new HashSet<string>(ids, StringComparer.OrdinalIgnoreCase);
        if (gone.Count == 0)
        {
            return projects;
        }

        return [.. projects
            .Where(p => !gone.Contains(p.Id) || p.OnGitHub)
            .Select(p => gone.Contains(p.Id)
                ? p with { LocalPath = null, LocalSize = 0, LocalSizeComplete = true, Safety = null, SafetyPending = false, SizePending = false, InCloudFolder = false, OriginUrl = null }
                : p)];
    }

    /// <summary>
    /// Puts one re-checked project into the list without touching the others: a clone (after a download, publish or push) replaces
    /// the row with its id, keeping what GitHub said about it, and any other row for the same folder (a folder that was "only on this
    /// PC" and is now published); a repository only on GitHub (added by URL) adds a row or fills in the GitHub side of an existing one.
    /// </summary>
    public static IReadOnlyList<Project> Upsert(IReadOnlyList<Project> projects, Project fresh)
    {
        ArgumentNullException.ThrowIfNull(projects);
        ArgumentNullException.ThrowIfNull(fresh);
        List<Project> list = [.. projects.Where(p => p.Id.Equals(fresh.Id, StringComparison.OrdinalIgnoreCase)
            || !(fresh.OnDisk && p.OnDisk && string.Equals(p.LocalPath, fresh.LocalPath, StringComparison.OrdinalIgnoreCase)))];
        int i = list.FindIndex(p => p.Id.Equals(fresh.Id, StringComparison.OrdinalIgnoreCase));
        if (i < 0)
        {
            list.Add(fresh);
            return list;
        }

        Project old = list[i];
        list[i] = fresh.OnDisk
            ? old with
            {
                LocalPath = fresh.LocalPath,
                LocalSize = fresh.LocalSize,
                LocalSizeComplete = fresh.LocalSizeComplete,
                Safety = fresh.Safety,
                SafetyPending = fresh.SafetyPending,
                SizePending = fresh.SizePending,
                InCloudFolder = fresh.InCloudFolder,
                OriginUrl = fresh.OriginUrl,
                LastActivity = Newest(old.LastActivity, fresh.LastActivity),
                LastOpened = fresh.LastOpened ?? old.LastOpened,
                Strategy = fresh.Strategy ?? old.Strategy,
                Account = fresh.Account ?? old.Account,
                IsPrivate = fresh.IsPrivate ?? old.IsPrivate,
                Description = fresh.Description.Length > 0 ? fresh.Description : old.Description,
                OnGitHub = old.OnGitHub || fresh.OnGitHub,
                RemoteKB = fresh.RemoteKB > 0 ? fresh.RemoteKB : old.RemoteKB,
            }
            : old with
            {
                OnGitHub = true,
                Account = fresh.Account ?? old.Account,
                IsPrivate = fresh.IsPrivate ?? old.IsPrivate,
                Description = fresh.Description.Length > 0 ? fresh.Description : old.Description,
                RemoteKB = fresh.RemoteKB > 0 ? fresh.RemoteKB : old.RemoteKB,
                LastActivity = Newest(old.LastActivity, fresh.LastActivity),
            };
        return list;
    }

    /// <summary>A row for a repository only on GitHub (added by URL).</summary>
    public static Project FromRemote(RemoteRepo repo)
    {
        ArgumentNullException.ThrowIfNull(repo);
        return new Project
        {
            Id = repo.NameWithOwner,
            Name = repo.Name,
            NameWithOwner = repo.NameWithOwner,
            Owner = repo.Owner,
            Description = repo.Description,
            IsPrivate = repo.IsPrivate,
            OnGitHub = true,
            Account = repo.Account,
            LastActivity = repo.PushedAt,
            RemoteKB = repo.DiskUsageKB,
        };
    }

    /// <summary>
    /// Where a (re)download goes: the folder it last lived in, else
    /// <c>&lt;workspace root&gt;\&lt;account or owner&gt;\&lt;name&gt;</c> (workspace root <c>%USERPROFILE%\Code</c>).
    /// </summary>
    public static string Destination(Project project, ProjectsState state, string profile)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(state);
        KnownRepo? known = state.Known.Find(k => k.NameWithOwner.Equals(project.NameWithOwner, StringComparison.OrdinalIgnoreCase));
        if (known?.LastPath is { Length: > 0 } last)
        {
            return last;
        }

        string root = state.WorkspaceRoot ?? Path.Join(profile, "Code");
        return Path.Join(root, project.Account ?? project.Owner, project.Name);
    }

    private static Project Attach(Project p, LocalClone c)
    {
        DateTimeOffset? activity = Newest(Newest(p.LastActivity, c.LastCommit), c.GitActivity);
        return p with
        {
            LocalPath = c.Path,
            LocalSize = c.Size,
            LocalSizeComplete = c.SizeComplete,
            Safety = c.Safety,
            SafetyPending = c.Safety is null && c.SafetyPending,
            SizePending = c.SizePending,
            LastActivity = activity,
            InCloudFolder = c.InCloudFolder,
            OriginUrl = Redact(c.OriginUrl),
        };
    }

    /// <summary>The URL without a user name or token in it (<c>https://user:token@host/x</c> becomes <c>https://host/x</c>).</summary>
    internal static string? Redact(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        int scheme = url.IndexOf("://", StringComparison.Ordinal);
        if (scheme < 0)
        {
            return url;
        }

        int slash = url.IndexOf('/', scheme + 3);
        string authority = slash < 0 ? url[(scheme + 3)..] : url[(scheme + 3)..slash];
        int at = authority.LastIndexOf('@');
        return at < 0 || url[..scheme].Equals("ssh", StringComparison.OrdinalIgnoreCase)
            ? url
            : url[..(scheme + 3)] + authority[(at + 1)..] + (slash < 0 ? string.Empty : url[slash..]);
    }

    private static DateTimeOffset? Newest(DateTimeOffset? a, DateTimeOffset? b)
        => a is null ? b : b is null ? a : a > b ? a : b;

    private static DateTimeOffset? Lookup(Dictionary<string, DateTimeOffset> map, string key)
        => map.TryGetValue(key, out DateTimeOffset v) ? v
            : map.FirstOrDefault(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase)) is { Key: not null } hit ? hit.Value : null;
}
