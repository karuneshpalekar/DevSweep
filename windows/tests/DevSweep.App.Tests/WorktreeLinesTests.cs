using DevSweep.App.ViewModels;
using DevSweep.Core.Projects.Git;
using Xunit;

namespace DevSweep.App.Tests;

/// <summary>The panel (the i button) lists each other worktree on its own line, and says where a worktree belongs.</summary>
public sealed class WorktreeLinesTests
{
    [Fact]
    public void Each_other_worktree_is_on_its_own_line()
    {
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var s = new RemovalSafety
        {
            Inspected = true,
            HasRemote = true,
            State = SafetyState.NotSafe,
            OtherWorktrees = [Path.Join(profile, "site", ".claude", "worktrees", "a-1"), @"D:\work\site-login"],
        };

        (bool ok, string text) = Assert.Single(ProjectsViewModel.WorktreeLines(s));

        Assert.False(ok);
        string[] lines = text.Split('\n');
        Assert.Equal(3, lines.Length);
        Assert.StartsWith("2 other worktrees use this repository", lines[0], StringComparison.Ordinal);
        Assert.Equal("• ~" + Path.DirectorySeparatorChar + Path.Join("site", ".claude", "worktrees", "a-1"), lines[1]);
        Assert.Equal(@"• D:\work\site-login", lines[2]);
    }

    [Fact]
    public void A_worktree_names_its_main_folder()
    {
        var s = new RemovalSafety { Inspected = true, HasRemote = true, State = SafetyState.NotSafe, LinkedWorktreeOf = @"D:\work\site" };

        (bool ok, string text) = Assert.Single(ProjectsViewModel.WorktreeLines(s));

        Assert.False(ok);
        Assert.Contains(@"git worktree of D:\work\site", text, StringComparison.Ordinal);
    }

    [Fact]
    public void No_worktrees_is_one_passed_line()
        => Assert.Equal((true, "No other worktrees"), Assert.Single(ProjectsViewModel.WorktreeLines(new RemovalSafety { Inspected = true, HasRemote = true, State = SafetyState.Safe })));
}
