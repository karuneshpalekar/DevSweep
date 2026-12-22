using System.CommandLine;
using DevSweep.Core.Agents;

namespace DevSweep.Cli.Commands;

/// <summary>
/// <c>devsweep skill</c> prints the agent skill; <c>devsweep skill install | remove</c> adds it to (or removes it from) Claude Code and
/// Codex; <c>devsweep skill status</c> says where each stands and whether devsweep is on PATH (the Mac's <c>devsweep skill</c>).
/// </summary>
internal static class SkillCommand
{
    public static Command Create()
    {
        var command = new Command("skill", "The skill that lets Claude Code and Codex run DevSweep's read-only checks; with no subcommand it is printed.");
        command.SetAction(_ =>
        {
            Console.Out.Write(Skills().Text);
            return 0;
        });
        var install = new Command("install", "Add the skill for Claude Code (~\\.claude\\skills) and Codex (~\\.agents\\skills), or update an older one.");
        install.SetAction(_ => Change(install: true));
        var remove = new Command("remove", "Remove the skill DevSweep added (a different skill called devsweep is left alone).");
        remove.SetAction(_ => Change(install: false));
        var status = new Command("status", "Whether each agent is on this PC and has the skill, and whether devsweep is on PATH.");
        status.SetAction(_ => Status());
        command.Subcommands.Add(install);
        command.Subcommands.Add(remove);
        command.Subcommands.Add(status);
        return command;
    }

    private static AgentSkills Skills()
    {
        string exe = Environment.ProcessPath is { Length: > 0 } self ? self : AgentSkillEnvironment.LocateDevSweep(AppContext.BaseDirectory);
        return new AgentSkills(AgentSkillEnvironment.Current(exe), new DiskSkillFiles());
    }

    private static int Change(bool install)
    {
        AgentSkills skills = Skills();
        bool failed = false;
        foreach (CodingAgent agent in AgentSkills.Agents)
        {
            SkillChange change = install ? skills.Install(agent) : skills.Remove(agent);
            string title = AgentSkills.Title(agent);
            if (!change.Succeeded)
            {
                Console.Out.WriteLine($"{title}: {change.Problem}");
                failed = true;
            }
            else
            {
                Console.Out.WriteLine(install ? $"{title}: {change.Path}" : $"{title}: removed");
            }
        }

        return failed ? 1 : 0;
    }

    private static int Status()
    {
        AgentSkills skills = Skills();
        foreach (CodingAgent agent in AgentSkills.Agents)
        {
            string present = skills.IsPresent(agent) ? "on this PC" : "not found on this PC";
            string state = skills.State(agent) switch
            {
                SkillState.Installed => "skill added",
                SkillState.Outdated => "an older DevSweep skill (run devsweep skill install to update it)",
                SkillState.NotOurs => "a different skill called devsweep is there",
                _ => "skill not added",
            };
            Console.Out.WriteLine($"{AgentSkills.Title(agent)}: {present}; {state}  ({skills.SkillFile(agent)})");
        }

        Console.Out.WriteLine(skills.DevSweepOnPath() is { } folder ? $"devsweep is on PATH: {folder}" : "devsweep is not on PATH.");
        return 0;
    }
}
