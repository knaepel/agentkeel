using AgentKeel.Core.Skills;

namespace AgentKeel.Core.Tests.Skills;

public sealed class SkillEditorTests : IDisposable
{
    private readonly TempMachine _machine = new();
    private readonly SkillEditor _editor;

    public SkillEditorTests() => _editor = new SkillEditor(_machine.Path("catalog", "skills"), _machine.Path("backups"));

    public void Dispose() => _machine.Dispose();

    private SkillLoadResult Load() => SkillCatalog.Load(_machine.Path("catalog", "skills"));

    [Fact]
    public void Create_NewSkill_PassesValidation()
    {
        // Arrange
        const string description = "Writes release notes: short, plain words.";

        // Act
        _editor.Create("work", "release-notes", description);

        // Assert
        var result = Load();
        Assert.Empty(result.Problems);
        var skill = Assert.Single(result.Skills);
        Assert.Equal(("release-notes", "work"), (skill.Name, skill.Scope));
    }

    [Theory]
    [InlineData("Release Notes")]
    [InlineData("release--notes")]
    [InlineData("")]
    public void Create_InvalidName_Throws(string name)
    {
        // Arrange
        var create = () => _editor.Create("common", name, "Does one thing.");

        // Act / Assert
        Assert.Throws<InvalidOperationException>(create);
    }

    [Fact]
    public void Create_NameUsedInAnotherScope_Throws()
    {
        // Arrange
        _editor.Create("work", "release-notes", "Does one thing.");

        // Act
        var create = () => _editor.Create("common", "release-notes", "Does one thing.");

        // Assert
        Assert.Throws<InvalidOperationException>(create);
    }

    [Fact]
    public void Move_ToAnotherScope_KeepsTheSkillValid()
    {
        // Arrange
        _editor.Create("common", "release-notes", "Does one thing.");

        // Act
        _editor.Move("release-notes", "common", "work");

        // Assert
        Assert.Equal("work", Assert.Single(Load().Skills).Scope);
    }

    [Fact]
    public void Delete_Skill_MovesItIntoTheBackups()
    {
        // Arrange
        _editor.Create("common", "release-notes", "Does one thing.");

        // Act
        var backup = _editor.Delete("release-notes", "common");

        // Assert
        Assert.Empty(Load().Skills);
        Assert.True(File.Exists(Path.Combine(backup, SkillCatalog.SkillFile)));
    }

    [Fact]
    public void TakeIntoCatalog_LocalSkill_MovesItIntoTheScope()
    {
        // Arrange
        var local = Path.Combine(_machine.ClaudeSkills, "old-copy");
        Directory.CreateDirectory(local);
        File.WriteAllText(Path.Combine(local, SkillCatalog.SkillFile), TestData.SkillFile("old-copy"));

        // Act
        _editor.TakeIntoCatalog(local, "common");

        // Assert
        Assert.False(Directory.Exists(local));
        Assert.Equal("old-copy", Assert.Single(Load().Skills).Name);
    }
}
