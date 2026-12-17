using AgentKeel.Core.Skills;

namespace AgentKeel.Core.Tests.Skills;

public class GitRepositoriesTests
{
    [Fact]
    public void Find_SkipsHiddenDependencyNestedAndLinkedFolders()
    {
        using var machine = new TempMachine();
        var workspace = machine.Dir("ws");
        var app = machine.Dir("ws", "group", "app");
        machine.Dir("ws", "group", "app", ".git");
        machine.Dir("ws", "group", "app", "nested", ".git");
        machine.Dir("ws", "node_modules", "lib", ".git");
        machine.Dir("ws", ".hidden", "repo", ".git");
        machine.Dir("ws", "bin", "repo", ".git");
        var outside = machine.Dir("outside");
        machine.Dir("outside", "repo", ".git");
        Directory.CreateSymbolicLink(Path.Combine(workspace, "linked"), outside);

        var found = GitRepositories.Find(workspace);

        Assert.Equal([app], found);
    }

    [Fact]
    public void Find_WorktreeWithGitFile_IsARepository()
    {
        using var machine = new TempMachine();
        var workspace = machine.Dir("ws");
        var worktree = machine.Dir("ws", "feature");
        File.WriteAllText(Path.Combine(worktree, ".git"), "gitdir: ../main/.git/worktrees/feature\n");

        var found = GitRepositories.Find(workspace);

        Assert.Equal([worktree], found);
    }

    [Fact]
    public void Find_StopsAtMaxDepth()
    {
        using var machine = new TempMachine();
        var workspace = machine.Dir("ws");
        var deepest = machine.Dir("ws", "a", "b", "c", "repo");
        machine.Dir("ws", "a", "b", "c", "repo", ".git");
        machine.Dir("ws", "a", "b", "c", "d", "too-deep", ".git");

        var found = GitRepositories.Find(workspace);

        Assert.Equal([deepest], found);
    }

    [Fact]
    public void Find_SkipsBuildFoldersRegardlessOfCase()
    {
        using var machine = new TempMachine();
        var workspace = machine.Dir("ws");
        machine.Dir("ws", "Build", "repo", ".git");
        machine.Dir("ws", "Target", "repo", ".git");

        var found = GitRepositories.Find(workspace);

        Assert.Empty(found);
    }

    [Fact]
    public void ExcludeFile_FakeWorktree_FollowsGitdirToCommonDirectory()
    {
        using var machine = new TempMachine();
        var main = machine.Dir("main");
        var gitDir = machine.Dir("main", ".git", "worktrees", "feature");
        File.WriteAllText(Path.Combine(gitDir, "commondir"), "../..\n");
        var worktree = machine.Dir("feature");
        File.WriteAllText(Path.Combine(worktree, ".git"), "gitdir: ../main/.git/worktrees/feature\n");

        var exclude = GitRepositories.ExcludeFile(worktree);

        Assert.Equal(Path.Combine(main, ".git", "info", "exclude"), exclude);
    }

    [Fact]
    public void ExcludeFile_GitFileWithoutCommondir_UsesGitdirItself()
    {
        using var machine = new TempMachine();
        var modules = machine.Dir("super", ".git", "modules", "sub");
        var sub = machine.Dir("super", "sub");
        File.WriteAllText(Path.Combine(sub, ".git"), "gitdir: " + modules + "\n");

        var exclude = GitRepositories.ExcludeFile(sub);

        Assert.Equal(Path.Combine(modules, "info", "exclude"), exclude);
    }

    [Fact]
    public void ExcludeFile_RealGitWorktree_MatchesGit()
    {
        using var machine = new TempMachine();
        var main = machine.Dir("main");
        TempMachine.Git(main, "init");
        TempMachine.Git(main, "commit", "--allow-empty", "-m", "init");
        var worktree = machine.Path("feature");
        TempMachine.Git(main, "worktree", "add", worktree);

        var exclude = GitRepositories.ExcludeFile(worktree);

        Assert.Equal(Path.Combine(main, ".git", "info", "exclude"), exclude);
    }
}
