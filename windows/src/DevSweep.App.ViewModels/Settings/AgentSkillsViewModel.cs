using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using DevSweep.App.ViewModels.Text;
using DevSweep.Core.Agents;

namespace DevSweep.App.ViewModels.Settings;

/// <summary>One agent's row in Settings, AI coding agents: whether it is on this PC, whether it has the skill, and which buttons apply.</summary>
public sealed record AgentSkillRow(CodingAgent Agent, string Title, bool IsPresent, SkillState State, string PresenceText, string StateText)
{
    public bool CanAdd => State == SkillState.NotInstalled;

    public bool CanUpdate => State == SkillState.Outdated;

    public bool CanRemove => State is SkillState.Installed or SkillState.Outdated;
}

/// <summary>
/// Settings, AI coding agents (the Mac's AgentSkillSettings): Add, Update or Remove DevSweep's skill for Claude Code and Codex, and
/// whether the <c>devsweep</c> command is on PATH. Every file change goes through <see cref="AgentSkills"/>, which only ever touches
/// the skill file it wrote.
/// </summary>
public sealed partial class AgentSkillsViewModel : ObservableObject
{
    private readonly AgentSkills _skills;

    public AgentSkillsViewModel(AgentSkills skills)
    {
        ArgumentNullException.ThrowIfNull(skills);
        _skills = skills;
        Refresh();
    }

    public ObservableCollection<AgentSkillRow> Rows { get; } = [];

    /// <summary>Why the last Add, Update or Remove changed nothing (null when it worked).</summary>
    [ObservableProperty]
    public partial string? Problem { get; set; }

    /// <summary>The folder holding devsweep.exe on PATH, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OnPath))]
    [NotifyPropertyChangedFor(nameof(PathText))]
    public partial string? PathFolder { get; set; }

    public bool OnPath => PathFolder is not null;

    /// <summary>The full path the skill names when devsweep isn't on PATH.</summary>
    public string DevSweepExe => _skills.Environment.DevSweepExe;

    public string PathText => PathFolder is { } folder
        ? $"On PATH, from {Shorten(folder)}. Agents and terminals opened from now on can run devsweep."
        : $"Not on PATH. The installer adds it; with the portable copy, run {Shorten(DevSweepExe)}. The skill names this full path, so agents can still run it.";

    public void Add(CodingAgent agent) => Apply(_skills.Install(agent));

    public void Update(CodingAgent agent) => Apply(_skills.Install(agent));

    public void Remove(CodingAgent agent) => Apply(_skills.Remove(agent));

    /// <summary>Looks again (the page does this when it opens: an agent or the installer may have changed things).</summary>
    public void Refresh()
    {
        Rows.Clear();
        foreach (CodingAgent agent in AgentSkills.Agents)
        {
            Rows.Add(Row(agent));
        }

        PathFolder = _skills.DevSweepOnPath();
    }

    private AgentSkillRow Row(CodingAgent agent)
    {
        string title = AgentSkills.Title(agent);
        bool present = _skills.IsPresent(agent);
        SkillState state = _skills.State(agent);
        string path = Shorten(_skills.SkillFile(agent));
        string presence = present ? $"{title} is on this PC." : $"{title} wasn't found on this PC. You can still add the skill for later.";
        string text = state switch
        {
            SkillState.Installed => $"Added at {path}",
            SkillState.Outdated => $"Different from this version's, at {path}",
            SkillState.NotOurs => $"You already have another skill at {path}, so DevSweep leaves it alone.",
            _ => "Not added",
        };
        return new AgentSkillRow(agent, title, present, state, presence, text);
    }

    private void Apply(SkillChange change)
    {
        Problem = change.Succeeded ? null : change.Problem;
        Refresh();
    }

    private string Shorten(string path) => Words.Path(path, _skills.Environment.Home);
}
