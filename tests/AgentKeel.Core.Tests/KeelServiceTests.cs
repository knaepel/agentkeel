using AgentKeel.Core.Agents;
using AgentKeel.Core.Catalog;
using AgentKeel.Core.Tests.Skills;

namespace AgentKeel.Core.Tests;

public sealed class KeelServiceTests : IDisposable
{
    private readonly TempMachine _machine = new();
    private readonly KeelService _service;

    public KeelServiceTests() => _service = new KeelService(_machine.Env);

    public void Dispose() => _machine.Dispose();

    [Fact]
    public void RenameGroup_GroupWithFolderOnThisMachine_KeepsTheFolderUnderTheNewName()
    {
        // Arrange
        var store = new CatalogStore(_machine.Catalog);
        store.Initialize();
        store.Save(new CatalogServer { Server = TestData.StdioServer("files"), Scope = "work" });
        var folder = _machine.Dir("projects");
        _service.SaveSettings(_service.Settings with { CatalogPath = _machine.Catalog, Workspaces = new Dictionary<string, string> { ["work"] = folder } });

        // Act
        _service.RenameGroup("work", "office");

        // Assert
        Assert.Equal(folder, Assert.Single(_service.Settings.Workspaces).Value);
        Assert.Equal("office", Assert.Single(_service.Settings.Workspaces).Key);
        Assert.Equal("office", Assert.Single(_service.LoadCatalog().Servers).Scope);
    }

    [Fact]
    public void RenameGroup_Refused_LeavesTheFolderMappingAlone()
    {
        var store = new CatalogStore(_machine.Catalog);
        store.Initialize();
        _service.SaveSettings(_service.Settings with { CatalogPath = _machine.Catalog, Workspaces = new Dictionary<string, string> { ["work"] = _machine.Dir("projects") } });

        Assert.Throws<InvalidOperationException>(() => _service.RenameGroup("work", "office"));

        Assert.Equal("work", Assert.Single(_service.Settings.Workspaces).Key);
    }

    [Fact]
    public void DeleteGroup_EmptyGroup_ForgetsItsFolderOnThisMachine()
    {
        var store = new CatalogStore(_machine.Catalog);
        store.Initialize();
        Directory.CreateDirectory(Path.Combine(store.McpDirectory, "work"));
        _service.SaveSettings(_service.Settings with { CatalogPath = _machine.Catalog, Workspaces = new Dictionary<string, string> { ["work"] = _machine.Dir("projects") } });

        _service.DeleteGroup("work");

        Assert.Empty(_service.Settings.Workspaces);
        Assert.DoesNotContain("work", store.Scopes());
    }

    [Fact]
    public void Plan_InstalledAgentWithoutConfigFile_CreatesTheFile()
    {
        // Arrange
        var configPath = _machine.Env.Combine(_machine.Env.XdgConfig, "opencode", "opencode.json");
        var snapshot = Snapshot(configPath, installed: true);
        var catalog = new CatalogLoadResult([new CatalogServer { Server = TestData.StdioServer() }], [], []);

        // Act
        var plan = Assert.Single(_service.Plan([snapshot], catalog));

        // Assert
        Assert.Equal(configPath, plan.Path);
        Assert.True(plan.HasChanges);
        Assert.Contains("\"mcp\": {", plan.NewContent, StringComparison.Ordinal);
        Assert.Contains("\"files\"", plan.NewContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Plan_AgentNotInstalled_IsLeftAlone()
    {
        // Arrange
        var configPath = _machine.Env.Combine(_machine.Env.XdgConfig, "opencode", "opencode.json");
        var snapshot = Snapshot(configPath, installed: false);
        var catalog = new CatalogLoadResult([new CatalogServer { Server = TestData.StdioServer() }], [], []);

        // Act
        var plans = _service.Plan([snapshot], catalog);

        // Assert
        Assert.Empty(plans);
    }

    [Fact]
    public void Plan_CoreAgentSwitchedOff_IsLeftAloneUntilSwitchedOn()
    {
        // Arrange
        var configPath = _machine.Env.Combine(_machine.Env.XdgConfig, "opencode", "opencode.json");
        var snapshot = Snapshot(configPath, installed: true);
        var catalog = new CatalogLoadResult([new CatalogServer { Server = TestData.StdioServer() }], [], []);

        // Act
        _service.SetSyncs(KnownAgents.OpenCode, false);
        var off = _service.Plan([snapshot], catalog, force: true);
        _service.SetSyncs(KnownAgents.OpenCode, true);
        var on = _service.Plan([snapshot], catalog);

        // Assert
        Assert.Empty(off);
        Assert.Single(on);
        Assert.Empty(_service.Settings.DisabledAgents);
    }

    [Theory]
    [InlineData("vibe")]
    [InlineData("cursor")]
    public void SetSyncs_RepeatedCalls_ListTheAgentAtMostOnce(string id)
    {
        var agent = KnownAgents.All.Single(a => a.Id == id);

        foreach (var on in new[] { true, true, false, false, true, false })
        {
            _service.SetSyncs(agent, on);

            Assert.Equal(on, _service.Syncs(agent));
            Assert.Equal(on, new KeelService(_machine.Env).Syncs(agent));
        }
        Assert.Equal(agent.Core ? 1 : 0, _service.Settings.DisabledAgents.Count + _service.Settings.Clients.Count);
    }

    private static AgentSnapshot Snapshot(string configPath, bool installed) =>
        new(
            new DetectedAgent(KnownAgents.OpenCode, configPath, ConfigExists: false) { Installed = installed },
            Content: null,
            Servers: [],
            Error: null);
}
