using AgentKeel.Core.Skills;

namespace AgentKeel.Core.Tests.Skills;

public class SkillPlannerTests
{
    [Fact]
    public void Plan_CommonSkill_LinksIntoClaudeAgentsAndVibe()
    {
        using var machine = new TempMachine();
        var skill = machine.AddSkill("common", "review");

        var plan = machine.Linker().Plan();

        var links = plan.Actions.Where(a => a.Kind == SkillActionKind.CreateLink).ToList();
        Assert.Equal(
            [Path.Combine(machine.AgentsSkills, "review"), Path.Combine(machine.ClaudeSkills, "review"), Path.Combine(machine.VibeSkills, "review")],
            links.Select(a => a.Path));
        Assert.All(links, a => Assert.Equal(skill, a.Target));
        Assert.Empty(plan.Errors);
    }

    [Fact]
    public void Apply_ThenPlan_IsIdempotent()
    {
        using var machine = new TempMachine();
        var skill = machine.AddSkill("common", "review");
        var repo = machine.Dir("workspaces", "work", "app");
        TempMachine.Git(repo, "init");
        machine.AddWorkspace("work");
        machine.AddSkill("work", "deploy");

        machine.ApplyAll();
        var second = machine.Linker().Plan();

        Assert.True(DirectoryLinks.PointsTo(Path.Combine(machine.ClaudeSkills, "review"), skill));
        Assert.Empty(second.Actions);
        Assert.Empty(second.Errors);
    }

    [Fact]
    public void Apply_WorkspaceScope_LinksRootRepositoriesAndWorktrees()
    {
        using var machine = new TempMachine();
        var workspace = machine.AddWorkspace("work");
        var deploy = machine.AddSkill("work", "deploy");
        var repo = machine.Dir("workspaces", "work", "app");
        TempMachine.Git(repo, "init");
        TempMachine.Git(repo, "commit", "--allow-empty", "-m", "init");
        var worktree = Path.Combine(workspace, "app-feature");
        TempMachine.Git(repo, "worktree", "add", worktree);

        machine.ApplyAll();

        foreach (var location in new[] { workspace, repo, worktree })
        {
            Assert.True(DirectoryLinks.PointsTo(Path.Combine(location, ".claude", "skills", "deploy"), deploy), location);
            Assert.True(DirectoryLinks.PointsTo(Path.Combine(location, ".agents", "skills", "deploy"), deploy), location);
        }
        Assert.False(DirectoryLinks.Exists(Path.Combine(machine.ClaudeSkills, "deploy")));
    }

    [Fact]
    public void Apply_Repository_AddsExactExcludeEntriesOnceAndLeavesGitignore()
    {
        using var machine = new TempMachine();
        machine.AddWorkspace("work");
        machine.AddSkill("work", "deploy");
        var repo = machine.Dir("workspaces", "work", "app");
        TempMachine.Git(repo, "init");
        var exclude = Path.Combine(repo, ".git", "info", "exclude");
        File.WriteAllText(exclude, "# own rule\n*.log");
        File.WriteAllText(Path.Combine(repo, ".gitignore"), "bin/\n");

        machine.ApplyAll();
        machine.ApplyAll();

        Assert.Equal(
            "# own rule\n*.log\n\n# AgentKeel skill links\n/.agents/skills/deploy\n/.claude/skills/deploy\n/.claude/worktrees/\n/.vibe/skills/deploy\n",
            File.ReadAllText(exclude));
        Assert.Equal("bin/\n", File.ReadAllText(Path.Combine(repo, ".gitignore")));
    }

    [Fact]
    public void Apply_Worktree_WritesExcludeOfMainRepository()
    {
        using var machine = new TempMachine();
        var workspace = machine.AddWorkspace("work");
        machine.AddSkill("work", "deploy");
        var main = machine.Dir("elsewhere", "main");
        TempMachine.Git(main, "init");
        TempMachine.Git(main, "commit", "--allow-empty", "-m", "init");
        TempMachine.Git(main, "worktree", "add", Path.Combine(workspace, "feature"));

        machine.ApplyAll();

        var content = File.ReadAllText(Path.Combine(main, ".git", "info", "exclude"));
        Assert.Contains("/.claude/skills/deploy\n", content, StringComparison.Ordinal);
        Assert.Contains("/.claude/worktrees/\n", content, StringComparison.Ordinal);
    }

    [Fact]
    public void Apply_CopyOfCatalogSkillInGlobalFolders_BacksUpThenLinksOrRemoves()
    {
        using var machine = new TempMachine();
        var review = machine.AddSkill("common", "review");
        machine.AddSkill("work", "deploy");
        var claudeCopy = TempMachine.WriteNativeSkill(machine.ClaudeSkills, "review");
        var codexCopy = TempMachine.WriteNativeSkill(machine.Path("home", ".codex", "skills"), "review");
        var leakedCopy = TempMachine.WriteNativeSkill(machine.ClaudeSkills, "deploy");

        var plan = machine.ApplyAll();

        Assert.Contains(plan.Actions, a => a.Kind == SkillActionKind.ReplaceCopy && a.Path == claudeCopy);
        Assert.Contains(plan.Actions, a => a.Kind == SkillActionKind.RemoveCopy && a.Path == codexCopy);
        Assert.Contains(plan.Actions, a => a.Kind == SkillActionKind.RemoveCopy && a.Path == leakedCopy);
        Assert.True(DirectoryLinks.PointsTo(claudeCopy, review));
        Assert.False(DirectoryLinks.Exists(codexCopy));
        Assert.False(DirectoryLinks.Exists(leakedCopy));
        var backups = Directory.GetDirectories(machine.Paths.BackupDirectory).Single();
        Assert.True(File.Exists(Path.Combine(backups, "manifest.json")));
        Assert.Equal(3, Directory.GetDirectories(backups).Count(d => File.Exists(Path.Combine(d, "SKILL.md"))));
    }

    [Fact]
    public void Plan_UnknownSkillForeignLinkAndManagedFolders_AreOnlyReported()
    {
        using var machine = new TempMachine();
        machine.AddSkill("common", "review");
        var unknown = TempMachine.WriteNativeSkill(machine.ClaudeSkills, "own-skill");
        TempMachine.WriteNativeSkill(machine.Path("home", ".claude", "skills", "synced"), "review");
        TempMachine.WriteNativeSkill(machine.Path("home", ".codex", "skills", ".system"), "review");
        var elsewhere = TempMachine.WriteNativeSkill(machine.Dir("elsewhere"), "review");
        var foreign = Path.Combine(machine.AgentsSkills, "review");
        Directory.CreateDirectory(machine.AgentsSkills);
        Directory.CreateSymbolicLink(foreign, elsewhere);

        var plan = machine.Linker().Plan();

        Assert.DoesNotContain(plan.Actions, a => a.Path == foreign || a.Path == unknown || a.Path.Contains("synced", StringComparison.Ordinal) || a.Path.Contains(".system", StringComparison.Ordinal));
        Assert.Contains(plan.Warnings, w => w.Contains(unknown, StringComparison.Ordinal));
        Assert.Contains(plan.Warnings, w => w.Contains(foreign, StringComparison.Ordinal));
        Assert.Contains(plan.Actions, a => a.Kind == SkillActionKind.CreateLink && a.Path == Path.Combine(machine.ClaudeSkills, "review"));
    }

    [Fact]
    public void Plan_ProjectSkillInRepository_IsPreservedAndAliasPointsToIt()
    {
        using var machine = new TempMachine();
        machine.AddWorkspace("work");
        machine.AddSkill("work", "deploy");
        var repo = machine.Dir("workspaces", "work", "app");
        TempMachine.Git(repo, "init");
        var projectSkill = TempMachine.WriteNativeSkill(Path.Combine(repo, ".claude", "skills"), "deploy");

        var plan = machine.Linker().Plan();

        Assert.DoesNotContain(plan.Actions, a => a.Path == projectSkill);
        Assert.Contains(plan.Warnings, w => w.Contains(projectSkill, StringComparison.Ordinal));
        var alias = Assert.Single(plan.Actions, a => a.Path == Path.Combine(repo, ".agents", "skills", "deploy"));
        Assert.Equal(projectSkill, alias.Target);
    }

    [Fact]
    public void Apply_SkillRemovedFromCatalog_RemovesOwnedLinkButNotForeignLink()
    {
        using var machine = new TempMachine();
        var review = machine.AddSkill("common", "review");
        machine.ApplyAll();
        var elsewhere = TempMachine.WriteNativeSkill(machine.Dir("elsewhere"), "notes");
        var foreign = Path.Combine(machine.ClaudeSkills, "notes");
        Directory.CreateSymbolicLink(foreign, elsewhere);
        Directory.Delete(review, recursive: true);

        var plan = machine.ApplyAll();

        Assert.Equal(3, plan.Actions.Count(a => a.Kind == SkillActionKind.RemoveLink));
        Assert.False(DirectoryLinks.Exists(Path.Combine(machine.ClaudeSkills, "review")));
        Assert.True(DirectoryLinks.PointsTo(foreign, elsewhere));
    }

    [Fact]
    public void Apply_SkillMovedToAnotherScope_MovesItsLinks()
    {
        using var machine = new TempMachine();
        var workspace = machine.AddWorkspace("work");
        var original = machine.AddSkill("common", "deploy");
        machine.ApplyAll();
        var moved = machine.AddSkill("work", "deploy");
        Directory.Delete(original, recursive: true);

        machine.ApplyAll();

        Assert.False(DirectoryLinks.Exists(Path.Combine(machine.ClaudeSkills, "deploy")));
        Assert.True(DirectoryLinks.PointsTo(Path.Combine(workspace, ".claude", "skills", "deploy"), moved));
    }

    [Fact]
    public void Apply_WorkspaceRemovedFromSettings_RemovesItsLinks()
    {
        using var machine = new TempMachine();
        var workspace = machine.AddWorkspace("work");
        machine.AddSkill("work", "deploy");
        machine.ApplyAll();
        machine.Workspaces.Clear();

        machine.ApplyAll();

        Assert.False(DirectoryLinks.Exists(Path.Combine(workspace, ".claude", "skills", "deploy")));
        Assert.False(DirectoryLinks.Exists(Path.Combine(workspace, ".agents", "skills", "deploy")));
    }

    [Fact]
    public void Apply_InvalidSkill_KeepsItsExistingLinks()
    {
        using var machine = new TempMachine();
        var review = machine.AddSkill("common", "review");
        machine.ApplyAll();
        File.WriteAllText(Path.Combine(review, "SKILL.md"), "---\nname: review\n---\n");

        var plan = machine.ApplyAll();

        Assert.Contains(plan.Warnings, w => w.Contains("common/review", StringComparison.Ordinal));
        Assert.DoesNotContain(plan.Actions, a => a.Kind == SkillActionKind.RemoveLink);
        Assert.Contains(Path.Combine(machine.ClaudeSkills, "review"), SkillLinkState.Load(machine.Linker().StateFile).Links.Keys);
    }

    [Fact]
    public void Apply_MissingWorkspaceFolder_RefusesAndChangesNothing()
    {
        using var machine = new TempMachine();
        machine.AddSkill("common", "review");
        machine.Workspaces["work"] = machine.Path("missing");
        var linker = machine.Linker();

        var plan = linker.Plan();
        var result = linker.Apply(plan);

        Assert.Contains(plan.Errors, e => e.Contains("not found", StringComparison.Ordinal));
        Assert.NotEmpty(result.Errors);
        Assert.False(DirectoryLinks.Exists(Path.Combine(machine.ClaudeSkills, "review")));
    }

    [Fact]
    public void Plan_OverlappingWorkspaces_IsAnError()
    {
        using var machine = new TempMachine();
        machine.AddWorkspace("work");
        machine.Workspaces["inner"] = machine.Dir("workspaces", "work", "inner");

        var plan = machine.Linker().Plan();

        Assert.Contains(plan.Errors, e => e.Contains("overlap", StringComparison.Ordinal));
    }

    [Fact]
    public void Apply_InstructionFiles_WritesBlockOnlyForInstalledAgents()
    {
        using var machine = new TempMachine();
        machine.Dir("home", ".pi", "agent");
        File.WriteAllText(Path.Combine(machine.Home, ".claude", "CLAUDE.md"), "# Mine\n");
        machine.Dir("catalog", "instructions");
        File.WriteAllText(Path.Combine(machine.Catalog, "instructions", "global.md"), "Use the catalog.\n");

        machine.ApplyAll();

        Assert.Equal($"# Mine\n\n{InstructionBlock.Begin}\nUse the catalog.\n{InstructionBlock.End}\n", File.ReadAllText(Path.Combine(machine.Home, ".claude", "CLAUDE.md")));
        Assert.True(File.Exists(Path.Combine(machine.Home, ".pi", "agent", "AGENTS.md")));
        Assert.True(File.Exists(Path.Combine(machine.Home, ".vibe", "AGENTS.md")));
        Assert.False(Directory.Exists(Path.Combine(machine.Home, ".codex")));
    }

    [Fact]
    public void Plan_AgentSwitchedOff_KeepsItsCopiesAndInstructions()
    {
        using var machine = new TempMachine();
        machine.AddSkill("common", "review");
        machine.AddSkill("work", "deploy");
        TempMachine.WriteNativeSkill(machine.VibeSkills, "review");
        TempMachine.WriteNativeSkill(machine.VibeSkills, "deploy");
        var repo = Path.Combine(machine.AddWorkspace("work"), "app");
        Directory.CreateDirectory(repo);
        TempMachine.Git(repo, "init");
        machine.DisabledAgents.Add("vibe");

        var plan = machine.ApplyAll();

        Assert.DoesNotContain(plan.Actions, a => a.Path.Contains(".vibe", StringComparison.Ordinal));
        Assert.DoesNotContain(plan.Warnings, w => w.Contains(".vibe", StringComparison.Ordinal));
        Assert.DoesNotContain(".vibe", File.ReadAllText(Path.Combine(repo, ".git", "info", "exclude")), StringComparison.Ordinal);
        Assert.True(DirectoryLinks.Exists(Path.Combine(machine.AgentsSkills, "review")));
        Assert.True(DirectoryLinks.Exists(Path.Combine(repo, ".claude", "skills", "deploy")));
        Assert.DoesNotContain(machine.Linker().Matrix().SelectMany(r => r.Cells), c => c == SkillCellState.Copy);
    }

    [Fact]
    public void Apply_AgentSwitchedOffAndOnAgain_KeepsThenCleansItsLinks()
    {
        using var machine = new TempMachine();
        var skill = machine.AddSkill("common", "review");
        var workspace = machine.AddWorkspace("work");
        machine.AddSkill("work", "deploy");
        string[] links = [Path.Combine(machine.VibeSkills, "review"), Path.Combine(workspace, ".vibe", "skills", "deploy")];
        machine.ApplyAll();

        // Switched off: the links stay, even when the skill leaves the catalog.
        machine.DisabledAgents.Add("vibe");
        Directory.Delete(skill, recursive: true);
        machine.ApplyAll();
        Assert.All(links, l => Assert.True(DirectoryLinks.Exists(l), l));

        // Switched on again: AgentKeel still knows the links are its own.
        machine.DisabledAgents.Clear();
        machine.ApplyAll();
        Assert.False(DirectoryLinks.Exists(links[0]));
        Assert.True(DirectoryLinks.Exists(links[1]));
    }

    [Fact]
    public void Plan_MalformedInstructionBlock_IsAnErrorNamingTheFile()
    {
        using var machine = new TempMachine();
        var file = Path.Combine(machine.Home, ".claude", "CLAUDE.md");
        File.WriteAllText(file, $"{InstructionBlock.Begin}\nno end\n");

        var plan = machine.Linker().Plan();

        Assert.Contains(plan.Errors, e => e.StartsWith(file, StringComparison.Ordinal));
        Assert.DoesNotContain(plan.Actions, a => a.Path == file);
    }

    /// <summary>Escapes a path for a JSON string (Windows paths contain backslashes).</summary>
    private static string J(string path) => path.Replace("\\", "\\\\", StringComparison.Ordinal);
}
