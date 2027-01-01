using AgentKeel.Core.Agents;
using AgentKeel.Core.Catalog;
using AgentKeel.Core.Environment;
using AgentKeel.Core.Skills;
using AgentKeel.Core.Tests.Skills;
using AgentKeel.Core.Uninstall;

namespace AgentKeel.Core.Tests;

public sealed class UninstallerTests : IDisposable
{
    private readonly TempMachine _machine = new();
    private readonly KeelService _service;

    public UninstallerTests()
    {
        _service = new KeelService(_machine.Env);
        new CatalogStore(_machine.Catalog).Initialize();
        _service.SaveSettings(_service.Settings with { CatalogPath = _machine.Catalog });
    }

    public void Dispose() => _machine.Dispose();

    private string ClaudeFile => _machine.Path("home", ".claude.json");

    private string Instructions => _machine.Path("home", ".claude", "CLAUDE.md");

    private List<AgentSnapshot> Scan() =>
        AgentDetector.Detect(_machine.Env, KnownAgents.All, Path.Exists).Select(d => AgentDetector.Read(d, File.ReadAllText)).ToList();

    /// <summary>A machine AgentKeel has been used on: one server and one skill applied, plus things the user did by hand.</summary>
    private void UseAgentKeel()
    {
        File.WriteAllText(ClaudeFile, """{ "theme": "dark", "mcpServers": { "own": { "command": "own-mcp" } } }""");
        File.WriteAllText(Instructions, "# My rules\n\n- Be brief.\n");
        new CatalogStore(_machine.Catalog).Save(new CatalogServer { Server = TestData.StdioServer("files") });
        _machine.AddSkill("common", "review");
        var catalog = _service.LoadCatalog();
        _service.Apply(_service.Plan(Scan(), catalog), catalog);
        _machine.ApplyAll();
    }

    [Fact]
    public void Run_UsedMachine_TakesOutWhatAgentKeelWroteAndKeepsTheRest()
    {
        // Arrange
        UseAgentKeel();
        Assert.Contains("files", File.ReadAllText(ClaudeFile), StringComparison.Ordinal);
        Assert.Contains(InstructionBlock.Begin, File.ReadAllText(Instructions), StringComparison.Ordinal);
        Assert.True(Directory.Exists(Path.Combine(_machine.ClaudeSkills, "review")));

        // Act
        var result = Uninstaller.Run(_service, Scan());

        // Assert
        Assert.Empty(result.Errors);
        var agent = File.ReadAllText(ClaudeFile);
        Assert.DoesNotContain("files", agent, StringComparison.Ordinal);
        Assert.Contains("own-mcp", agent, StringComparison.Ordinal);
        Assert.Contains("\"theme\"", agent, StringComparison.Ordinal);
        Assert.Equal("# My rules\n\n- Be brief.\n", File.ReadAllText(Instructions));
        Assert.False(Path.Exists(Path.Combine(_machine.ClaudeSkills, "review")));
        Assert.False(File.Exists(_machine.Paths.SettingsFile));
        Assert.False(File.Exists(_machine.Paths.SyncStateFile));
    }

    [Fact]
    public void Run_AgentSwitchedOffAfterUse_StillTakesOutWhatAgentKeelWrote()
    {
        UseAgentKeel();
        _service.SetSyncs(KnownAgents.ClaudeCode, false);

        var result = Uninstaller.Run(_service, Scan());

        Assert.Empty(result.Errors);
        Assert.DoesNotContain("files", File.ReadAllText(ClaudeFile), StringComparison.Ordinal);
        Assert.Contains("own-mcp", File.ReadAllText(ClaudeFile), StringComparison.Ordinal);
        Assert.Equal("# My rules\n\n- Be brief.\n", File.ReadAllText(Instructions));
        Assert.False(Path.Exists(Path.Combine(_machine.ClaudeSkills, "review")));
    }

    [Fact]
    public void Run_UsedMachine_KeepsTheCatalogAndTheBackups()
    {
        UseAgentKeel();

        var result = Uninstaller.Run(_service, Scan());

        Assert.True(File.Exists(Path.Combine(_machine.Catalog, "mcp", "common", "files.toml")));
        Assert.True(File.Exists(Path.Combine(_machine.Catalog, "skills", "common", "review", "SKILL.md")));
        Assert.NotEmpty(Directory.EnumerateFileSystemEntries(_machine.Paths.BackupDirectory));
        Assert.Contains(result.Left, line => line.Contains(_machine.Catalog, StringComparison.Ordinal));
        Assert.Contains(result.Left, line => line.Contains(_machine.Paths.BackupDirectory, StringComparison.Ordinal));
    }

    [Fact]
    public void Run_WithoutBackups_RemovesAllLocalData()
    {
        UseAgentKeel();

        Uninstaller.Run(_service, Scan(), keepBackups: false);

        Assert.False(Directory.Exists(_machine.Paths.StateDirectory));
        Assert.False(Directory.Exists(_machine.Paths.ConfigDirectory));
    }

    [Fact]
    public void Run_ServerChangedByHandInTheAgent_StaysAndIsReported()
    {
        UseAgentKeel();
        File.WriteAllText(ClaudeFile, File.ReadAllText(ClaudeFile).Replace(TestData.StdioServer().Command!, "changed-by-hand", StringComparison.Ordinal));

        var result = Uninstaller.Run(_service, Scan());

        Assert.Contains("changed-by-hand", File.ReadAllText(ClaudeFile), StringComparison.Ordinal);
        Assert.Contains(result.Left, line => line.Contains("'files'", StringComparison.Ordinal));
    }

    [Fact]
    public void DesktopFiles_Linux_AreTheOnesTheAppImageCreates()
    {
        var files = Uninstaller.DesktopFiles(TestData.Linux());

        Assert.Contains("/home/alex/.local/bin/keel", files);
        Assert.Contains("/home/alex/.local/share/agentkeel", files);
        Assert.Contains("/home/alex/.local/share/applications/agentkeel.desktop", files);
        Assert.Contains("/home/alex/.config/autostart/agentkeel.desktop", files);
    }

    [Fact]
    public void DesktopFiles_WindowsAndMac_AreNone()
    {
        Assert.Empty(Uninstaller.DesktopFiles(TestData.Windows()));
        Assert.Empty(Uninstaller.DesktopFiles(TestData.Mac()));
    }
}
