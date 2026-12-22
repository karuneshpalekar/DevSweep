using DevSweep.Core.Projects;
using DevSweep.Core.Projects.Git;
using Xunit;

namespace DevSweep.Core.Tests.Projects;

/// <summary>A worktree reason is a few words in the list; the paths are only in the panel.</summary>
public sealed class WorktreeStatusTests
{
    private static Project With(RemovalSafety safety) => new()
    {
        Id = "p",
        Name = "site",
        NameWithOwner = "octo/site",
        LocalPath = @"C:\Users\alex\Documents\site",
        Safety = safety,
    };

    private static RemovalSafety NotSafe(IReadOnlyList<string>? others = null, string? linkedTo = null) => new()
    {
        Inspected = true,
        HasRemote = true,
        State = SafetyState.NotSafe,
        OtherWorktrees = others ?? [],
        LinkedWorktreeOf = linkedTo,
    };

    [Fact]
    public void A_repository_with_other_worktrees_says_how_many_without_their_paths()
    {
        Project project = With(NotSafe(others: [@"C:\Users\alex\Documents\site\.claude\worktrees\a-1", @"C:\Users\alex\Documents\site\.claude\worktrees\b-2", @"C:\Users\alex\Documents\site-login"]));

        Assert.Equal("Has 3 other worktrees", project.StatusText);
        Assert.DoesNotContain(@"C:\", project.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public void A_worktree_says_so_in_a_few_words()
        => Assert.Equal("A git worktree", With(NotSafe(linkedTo: @"C:\Users\alex\Documents\site")).StatusText);

    [Fact]
    public void Commits_and_changes_still_come_first()
    {
        RemovalSafety s = NotSafe(others: [@"C:\x\other"]) with { UnpushedCommits = 2 };

        Assert.Equal("2 commits not pushed", With(s).StatusText);
    }
}
