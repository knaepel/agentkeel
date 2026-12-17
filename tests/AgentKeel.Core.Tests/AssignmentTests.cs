using AgentKeel.Core.Agents;
using AgentKeel.Core.Catalog;
using AgentKeel.Core.Matrix;
using AgentKeel.Core.Mcp;
using AgentKeel.Core.Tests.Skills;

namespace AgentKeel.Core.Tests;

public sealed class AssignmentTests : IDisposable
{
    private readonly TempMachine _machine = new();
    private readonly KeelService _service;

    public AssignmentTests() => _service = new KeelService(_machine.Env);

    public void Dispose() => _machine.Dispose();

    [Fact]
    public void Matrix_ProjectOnlyServer_ShowsAProjectsRow()
    {
        // Arrange
        AgentSnapshot[] snapshots = [Snapshot(KnownAgents.ClaudeCode), Snapshot(KnownAgents.ClaudeDesktop)];
        var entry = new CatalogServer { Server = TestData.HttpServer(), Scope = "work" };
        var catalog = new CatalogLoadResult([entry], [], []);

        // Act
        var row = Assert.Single(_service.Matrix(snapshots, catalog));

        // Assert
        Assert.Equal([CellState.Projects, CellState.Unsupported], row.Cells.Select(c => c.State));
        Assert.False(row.HasDrift);
    }

    [Fact]
    public void Matrix_ProjectOnlyServerAlsoInAUserFile_ShowsOneRow()
    {
        // Arrange
        AgentSnapshot[] snapshots = [Snapshot(KnownAgents.ClaudeCode, TestData.StdioServer("files"))];
        var entry = new CatalogServer { Server = TestData.StdioServer("files"), Scope = "work" };

        // Act
        var rows = _service.Matrix(snapshots, new CatalogLoadResult([entry], [], []));

        // Assert
        Assert.Equal(CellState.Projects, Assert.Single(Assert.Single(rows).Cells).State);
    }

    [Theory]
    [InlineData("common", new string[0], ServerAssignment.Gets)]
    [InlineData("common", new[] { "claude-code" }, ServerAssignment.Excluded)]
    [InlineData("work", new string[0], ServerAssignment.NoGroupFolder)]
    public void Assignment_CoreAgent_GivesTheReason(string scope, string[] exclude, ServerAssignment expected)
    {
        // Arrange
        var entry = new CatalogServer { Server = TestData.StdioServer(), Scope = scope, Exclude = exclude };

        // Act
        var assignment = _service.Assignment(entry, KnownAgents.ClaudeCode);

        // Assert
        Assert.Equal(expected, assignment);
    }

    [Fact]
    public void Assignment_ProjectGroupWithFolder_IsProjectsOnly()
    {
        // Arrange
        _service.SaveSettings(_service.Settings with { Workspaces = new Dictionary<string, string> { ["work"] = _machine.Path("work") } });
        var entry = new CatalogServer { Server = TestData.StdioServer(), Scope = "work" };

        // Act
        var assignment = _service.Assignment(entry, KnownAgents.ClaudeCode);

        // Assert
        Assert.Equal(ServerAssignment.ProjectsOnly, assignment);
    }

    [Fact]
    public void Assignment_RemoteServerForClaudeDesktop_IsUnsupported()
    {
        // Arrange
        var entry = new CatalogServer { Server = TestData.HttpServer() };

        // Act
        var assignment = _service.Assignment(entry, KnownAgents.ClaudeDesktop);

        // Assert
        Assert.Equal(ServerAssignment.Unsupported, assignment);
    }

    [Fact]
    public void Assignment_FurtherClientNotEnabled_IsNotSynced()
    {
        // Arrange
        var client = KnownAgents.All.First(a => !a.Core);
        var entry = new CatalogServer { Server = TestData.StdioServer() };

        // Act
        var assignment = _service.Assignment(entry, client);

        // Assert
        Assert.Equal(ServerAssignment.AgentNotSynced, assignment);
    }

    private static AgentSnapshot Snapshot(AgentDefinition agent, params McpServer[] servers)
    {
        var content = agent.Format.Write(null, servers, []);
        return new(new DetectedAgent(agent, "/home/alex/agent.json", true), content, agent.Format.Read(content), null);
    }
}
