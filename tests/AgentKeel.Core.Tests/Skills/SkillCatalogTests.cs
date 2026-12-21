using AgentKeel.Core.Skills;

namespace AgentKeel.Core.Tests.Skills;

public class SkillCatalogTests
{
    [Fact]
    public void Load_InvalidAndDuplicateSkills_AreSkippedAndReported()
    {
        using var machine = new TempMachine();
        machine.AddSkill("common", "review");
        machine.AddSkill("common", "notes");
        machine.AddSkill("work", "notes");
        var broken = machine.AddSkill("work", "deploy");
        File.WriteAllText(Path.Combine(broken, "SKILL.md"), TestData.SkillFile("deploy-old"));

        var result = SkillCatalog.Load(Path.Combine(machine.Catalog, "skills"));

        Assert.Equal(["review"], result.Skills.Select(s => s.Name));
        Assert.Equal(["deploy", "notes"], result.HeldNames.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Matrix_ShowsLinksCopiesForeignLinksAndUnknownSkills()
    {
        using var machine = new TempMachine();
        machine.AddSkill("common", "review");
        machine.ApplyAll();
        TempMachine.WriteNativeSkill(machine.Path("home", ".codex", "skills"), "review");
        TempMachine.WriteNativeSkill(machine.Path("home", ".pi", "agent", "skills"), "own");

        var rows = machine.Linker().Matrix();

        var review = Assert.Single(rows, r => r.Name == "review");
        Assert.Equal(
            [SkillCellState.Linked, SkillCellState.Linked, SkillCellState.Missing, SkillCellState.Missing, SkillCellState.Copy, SkillCellState.Missing, SkillCellState.Linked],
            review.Cells);
        var own = Assert.Single(rows, r => r.Name == "own");
        Assert.False(own.InCatalog);
        Assert.Equal(SkillCellState.Copy, own.Cells[3]);
    }

    [Fact]
    public async Task Watcher_NewRepository_RaisesOneDebouncedEvent()
    {
        using var machine = new TempMachine();
        var workspace = machine.Dir("ws");
        using var watcher = new SkillWatcher([workspace], TimeSpan.FromMilliseconds(200));
        var raised = new TaskCompletionSource();
        watcher.RepositoriesChanged += (_, _) => raised.TrySetResult();

        var app = machine.Dir("ws", "group", "app");
        await Task.Delay(300, TestContext.Current.CancellationToken); // let the watcher pick up the new folders

        TempMachine.Git(app, "init");

        await raised.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Watcher_RepositoriesPresentAtStart_DoNotRaiseChanged()
    {
        using var machine = new TempMachine();
        var workspace = machine.Dir("ws");
        machine.Dir("ws", "app", ".git");
        using var watcher = new SkillWatcher([workspace], TimeSpan.FromMilliseconds(100));
        var raised = false;
        watcher.RepositoriesChanged += (_, _) => raised = true;

        await Task.Delay(500, TestContext.Current.CancellationToken);

        Assert.False(raised);
    }

    [Theory]
    [InlineData("/ws/app/.git", true)]
    [InlineData("/ws/app/.gitignore", false)]
    [InlineData("/ws/app/src", false)]
    public void IsRepositoryMarker_RecognizesGitFolderOrFile(string path, bool expected)
    {
        Assert.Equal(expected, SkillWatcher.IsRepositoryMarker(path));
    }
}
