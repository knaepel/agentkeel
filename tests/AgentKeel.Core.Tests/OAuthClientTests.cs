using AgentKeel.Core.Agents;
using AgentKeel.Core.Catalog;
using AgentKeel.Core.Environment;
using AgentKeel.Core.Matrix;
using AgentKeel.Core.Mcp;
using AgentKeel.Core.Sync;

namespace AgentKeel.Core.Tests;

public class OAuthClientTests
{
    private static readonly SecretDelivery NoKeelRun = new(null, TestData.Linux());

    [Theory]
    [InlineData("claude-code")]
    [InlineData("codex")]
    [InlineData("opencode")]
    [InlineData("vibe")]
    [InlineData("grok")]
    public void Plan_ClientAddedToCatalog_UpdatesTheEntryOnce(string agentId)
    {
        // Arrange
        var agent = Agent(agentId);
        var before = TestData.OAuthServer();
        var entry = Entry(TestData.OAuthServer(TestData.Client()));
        var written = Written(before);

        // Act
        var plan = SyncPlanner.Plan(agentId, Snapshot(agent, before), [entry], written, NoKeelRun);

        // Assert
        Assert.Empty(plan.Conflicts);
        Assert.Equal(ChangeKind.Update, Assert.Single(plan.Changes).Kind);
        Assert.Equal(TestData.Client(), Assert.Single(agent.Format.Read(plan.NewContent!)).OAuthClient);
        Assert.Empty(SyncPlanner.Plan(agentId, Read(agent, plan.NewContent!), [entry], plan.WrittenAfter, NoKeelRun).Changes);
    }

    [Theory]
    [InlineData("claude-code")]
    [InlineData("codex")]
    [InlineData("opencode")]
    [InlineData("vibe")]
    [InlineData("grok")]
    public void Plan_ClientOnlyInTheAgent_IsLeftAlone(string agentId)
    {
        // Arrange
        var entry = Entry(TestData.OAuthServer());
        var snapshot = Snapshot(Agent(agentId), TestData.OAuthServer(TestData.Client()));

        // Act
        var plan = SyncPlanner.Plan(agentId, snapshot, [entry], Written(entry.Server), NoKeelRun);

        // Assert
        Assert.Empty(plan.Conflicts);
        Assert.Empty(plan.Changes);
    }

    [Theory]
    [InlineData("claude-code")]
    [InlineData("codex")]
    [InlineData("opencode")]
    [InlineData("vibe")]
    [InlineData("grok")]
    public void Plan_AgentHasItsOwnOtherClient_IsConflict(string agentId)
    {
        // Arrange
        var entry = Entry(TestData.OAuthServer(TestData.Client()));
        var snapshot = Snapshot(Agent(agentId), TestData.OAuthServer(TestData.Client("hand-made")));

        // Act
        var plan = SyncPlanner.Plan(agentId, snapshot, [entry], Written(TestData.OAuthServer()), NoKeelRun);

        // Assert
        Assert.Single(plan.Conflicts);
        Assert.Empty(plan.Changes);
    }

    [Theory]
    [InlineData("claude-code")]
    [InlineData("codex")]
    [InlineData("opencode")]
    [InlineData("vibe")]
    [InlineData("grok")]
    public void Plan_CatalogChangesTheClientItWrote_Updates(string agentId)
    {
        // Arrange
        var old = TestData.OAuthServer(TestData.Client("old-client", 4000));
        var entry = Entry(TestData.OAuthServer(TestData.Client("new-client", null)));
        var agent = Agent(agentId);

        // Act
        var plan = SyncPlanner.Plan(agentId, Snapshot(agent, old), [entry], Written(old), NoKeelRun);

        // Assert
        Assert.Empty(plan.Conflicts);
        Assert.Equal(new OAuthClient("new-client"), Assert.Single(agent.Format.Read(plan.NewContent!)).OAuthClient);
    }

    [Theory]
    [InlineData("pi")]
    public void Plan_AgentWithoutClientSupport_StaysInSync(string agentId)
    {
        // Arrange
        var entry = Entry(TestData.OAuthServer(TestData.Client()));
        var snapshot = Snapshot(Agent(agentId), TestData.OAuthServer());

        // Act
        var plan = SyncPlanner.Plan(agentId, snapshot, [entry], Written(TestData.OAuthServer()), NoKeelRun);

        // Assert
        Assert.Empty(plan.Conflicts);
        Assert.Empty(plan.Changes);
    }

    [Fact]
    public void ClaudeCodeWrite_KeepsOtherOAuthSettings()
    {
        // Arrange
        var content = """
            { "mcpServers": { "docs": { "type": "http", "url": "https://mcp.example.com/mcp",
              "oauth": { "scopes": "read", "callbackPort": 1234 } } } }
            """;

        // Act
        var result = KnownAgents.ClaudeCode.Format.Write(content, [TestData.OAuthServer(TestData.Client())], []);

        // Assert
        Assert.Contains("\"scopes\": \"read\"", result, StringComparison.Ordinal);
        Assert.Equal(TestData.Client(), Assert.Single(KnownAgents.ClaudeCode.Format.Read(result)).OAuthClient);
    }

    [Fact]
    public void CodexWrite_KeepsOtherOAuthKeysAndFollowingSections()
    {
        // Arrange
        var content = """
            [mcp_servers.docs]
            url = "https://mcp.example.com/mcp"
            startup_timeout_sec = 20

            [mcp_servers.docs.oauth]
            client_id = "old-client"
            callback_url = "http://127.0.0.1/callback"

            [profiles.fast]
            model = "example"
            """;

        // Act
        var result = KnownAgents.Codex.Format.Write(content, [TestData.OAuthServer(TestData.Client())], []);

        // Assert
        Assert.Contains("callback_url = \"http://127.0.0.1/callback\"", result, StringComparison.Ordinal);
        Assert.Contains("startup_timeout_sec = 20", result, StringComparison.Ordinal);
        Assert.Contains("[profiles.fast]", result, StringComparison.Ordinal);
        Assert.DoesNotContain("old-client", result, StringComparison.Ordinal);
        Assert.Equal(TestData.Client(), Assert.Single(KnownAgents.Codex.Format.Read(result)).OAuthClient);
    }

    [Fact]
    public void CodexWrite_InlineOAuthTable_IsRefused()
    {
        // Arrange
        var content = """
            [mcp_servers.docs]
            url = "https://mcp.example.com/mcp"
            oauth = { client_id = "old-client" }
            """;

        // Act
        var write = () => KnownAgents.Codex.Format.Write(content, [TestData.OAuthServer(TestData.Client())], []);

        // Assert
        Assert.Throws<McpConfigException>(write);
    }

    [Theory]
    [InlineData(8975)]
    [InlineData(null)]
    public void CatalogStore_SerializeThenParse_KeepsTheClient(int? port)
    {
        // Arrange
        var content = CatalogStore.Serialize(Entry(TestData.OAuthServer(TestData.Client(port: port))));

        // Act
        var parsed = CatalogStore.Parse("docs", "common", content);

        // Assert
        Assert.Equal(TestData.Client(port: port), parsed.Server.OAuthClient);
        Assert.True(parsed.Server.UsesOAuth);
    }

    [Theory]
    [InlineData("oauth_callback_port = 8975")]
    [InlineData("oauth_client_id = \"app\"\noauth_callback_port = 70000")]
    [InlineData("oauth_client_id = \"app\"\noauth_callback_port = \"8975\"")]
    public void CatalogStore_Parse_RejectsUnusableCallbackPort(string lines)
    {
        // Arrange
        var content = $"transport = \"http\"\nurl = \"https://mcp.example.com/mcp\"\n{lines}\n";

        // Act
        var parse = () => CatalogStore.Parse("docs", "common", content);

        // Assert
        Assert.Throws<McpConfigException>(parse);
    }

    [Fact]
    public void Import_PreferredAgentHasNoClient_TakesItFromAnotherAgent()
    {
        // Arrange
        AgentSnapshot[] snapshots =
        [
            Snapshot(KnownAgents.OpenCode, TestData.OAuthServer()),
            Snapshot(KnownAgents.ClaudeCode, TestData.OAuthServer(TestData.Client())),
        ];

        // Act
        var imported = Importer.Import(snapshots, [], preferAgentId: "opencode");

        // Assert
        Assert.Equal(TestData.Client(), Assert.Single(imported).Server.OAuthClient);
    }

    [Fact]
    public void Matrix_AgentWithoutClientSupport_StillMatchesTheCatalog()
    {
        // Arrange
        AgentSnapshot[] snapshots = [Snapshot(KnownAgents.Pi, TestData.OAuthServer())];
        var catalog = new Dictionary<string, McpServer> { ["docs"] = TestData.OAuthServer(TestData.Client()) };

        // Act
        var rows = McpMatrix.Build(snapshots, catalog);

        // Assert
        Assert.Equal(CellState.Match, Assert.Single(Assert.Single(rows).Cells).State);
    }

    private static AgentDefinition Agent(string id) => KnownAgents.All.Single(a => a.Id == id);

    private static CatalogServer Entry(McpServer server) => new() { Server = server };

    private static Dictionary<string, string> Written(McpServer server) => new() { [server.Name] = server.DefinitionKey() };

    private static AgentSnapshot Snapshot(AgentDefinition agent, McpServer server) =>
        Read(agent, agent.Format.Write(null, [server], []));

    private static AgentSnapshot Read(AgentDefinition agent, string content) =>
        new(new DetectedAgent(agent, "/home/alex/agent.json", true), content, agent.Format.Read(content), null);
}
