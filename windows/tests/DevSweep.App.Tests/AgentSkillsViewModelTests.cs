using DevSweep.App.ViewModels;
using DevSweep.App.ViewModels.Sample;
using DevSweep.App.ViewModels.Settings;
using DevSweep.Core.Agents;
using Xunit;

namespace DevSweep.App.Tests;

/// <summary>P24: Settings, AI coding agents, on profiles that only exist in memory (never the real profile or PATH).</summary>
public sealed class AgentSkillsViewModelTests
{
    private const string Home = @"C:\Users\pat";
    private const string Exe = @"C:\Users\pat\AppData\Local\Programs\DevSweep\scripts\devsweep.exe";

    private static (AgentSkillsViewModel Vm, MemorySkillFiles Files) Make(string? path = null)
    {
        var files = new MemorySkillFiles();
        return (new AgentSkillsViewModel(new AgentSkills(new AgentSkillEnvironment(Home, null, path, Exe), files)), files);
    }

    [Fact]
    public void Settings_uses_the_sample_profile_with_Claude_Code_added_and_Codex_missing()
    {
        AgentSkillsViewModel vm = new MainViewModel(new SampleBackend(), new AppSettingsStore(null)).SettingsPage.Agents;
        AgentSkillRow claude = vm.Rows.Single(r => r.Agent == CodingAgent.ClaudeCode);
        AgentSkillRow codex = vm.Rows.Single(r => r.Agent == CodingAgent.Codex);
        Assert.Equal(["Claude Code", "Codex"], vm.Rows.Select(r => r.Title));
        Assert.True(claude.IsPresent);
        Assert.Equal(SkillState.Installed, claude.State);
        Assert.Equal(@"Added at ~\.claude\skills\devsweep\SKILL.md", claude.StateText);
        Assert.True(claude.CanRemove);
        Assert.False(claude.CanAdd);
        Assert.False(codex.IsPresent);
        Assert.Contains("wasn't found", codex.PresenceText, StringComparison.Ordinal);
        Assert.True(codex.CanAdd);
        Assert.True(vm.OnPath);
        Assert.StartsWith(@"On PATH, from ~\AppData\Local\Programs\DevSweep\scripts.", vm.PathText, StringComparison.Ordinal);
    }

    [Fact]
    public void Add_Update_and_Remove_change_the_rows()
    {
        (AgentSkillsViewModel vm, MemorySkillFiles files) = Make();
        Assert.All(vm.Rows, r => Assert.Equal("Not added", r.StateText));

        vm.Add(CodingAgent.Codex);
        Assert.Null(vm.Problem);
        AgentSkillRow codex = vm.Rows.Single(r => r.Agent == CodingAgent.Codex);
        Assert.Equal(SkillState.Installed, codex.State);
        Assert.Equal(@"Added at ~\.agents\skills\devsweep\SKILL.md", codex.StateText);
        Assert.Contains(Exe, files.ReadText(Home + @"\.agents\skills\devsweep\SKILL.md"), StringComparison.Ordinal);

        files.WriteText(Home + @"\.agents\skills\devsweep\SKILL.md", "---\nname: devsweep\n---\n\n# DevSweep\n\nOlder.\n");
        vm.Refresh();
        codex = vm.Rows.Single(r => r.Agent == CodingAgent.Codex);
        Assert.True(codex.CanUpdate && codex.CanRemove && !codex.CanAdd);
        Assert.StartsWith("Different from this version's", codex.StateText, StringComparison.Ordinal);
        vm.Update(CodingAgent.Codex);
        Assert.Equal(SkillState.Installed, vm.Rows.Single(r => r.Agent == CodingAgent.Codex).State);

        vm.Remove(CodingAgent.Codex);
        Assert.Equal(SkillState.NotInstalled, vm.Rows.Single(r => r.Agent == CodingAgent.Codex).State);
        Assert.False(files.FileExists(Home + @"\.agents\skills\devsweep\SKILL.md"));
    }

    [Fact]
    public void Someone_elses_skill_is_left_alone_and_the_reason_is_shown()
    {
        (AgentSkillsViewModel vm, MemorySkillFiles files) = Make();
        files.AddFile(Home + @"\.claude\skills\devsweep\SKILL.md", "---\nname: devsweep\n---\nmine\n");
        vm.Refresh();
        AgentSkillRow claude = vm.Rows.Single(r => r.Agent == CodingAgent.ClaudeCode);
        Assert.Equal(SkillState.NotOurs, claude.State);
        Assert.False(claude.CanAdd || claude.CanUpdate || claude.CanRemove);
        vm.Add(CodingAgent.ClaudeCode);
        Assert.Contains("different skill", vm.Problem, StringComparison.Ordinal);
        Assert.Equal("---\nname: devsweep\n---\nmine\n", files.ReadText(Home + @"\.claude\skills\devsweep\SKILL.md"));
    }

    [Fact]
    public void Without_devsweep_on_PATH_the_full_path_is_given()
    {
        (AgentSkillsViewModel vm, _) = Make(@"C:\Windows\system32");
        Assert.False(vm.OnPath);
        Assert.Contains(@"run ~\AppData\Local\Programs\DevSweep\scripts\devsweep.exe", vm.PathText, StringComparison.Ordinal);
    }

    [Fact]
    public void The_section_is_found_by_the_words_people_use()
    {
        Assert.Equal("agents", SettingsSections.Matching("claude skill").Single().Id);
        Assert.Contains(SettingsSections.Matching("codex"), s => s.Id == "agents");
        Assert.Equal("privacy", SettingsSections.GroupOf("agents"));
    }
}
