using AgentKeel.Core.Agents;
using AgentKeel.Core.Catalog;
using AgentKeel.Core.Environment;
using AgentKeel.Core.Mcp;
using AgentKeel.Core.Sync;

namespace AgentKeel.Core.Tests;

public class SyncPlannerTests
{
    private static readonly SecretDelivery NoKeelRun = new(null, TestData.Linux());

    private static McpServer Server(string name, string command = "run") => new() { Name = name, Command = command };

    private static AgentSnapshot Snapshot(AgentDefinition agent, params McpServer[] servers)
    {
        var content = agent.Format.Write(null, servers, []);
        return new AgentSnapshot(new DetectedAgent(agent, "/home/alex/agent.json", true), content, agent.Format.Read(content), null);
    }

    private static CatalogServer Entry(McpServer server) => new() { Server = server };

    [Fact]
    public void Plan_NewCatalogServer_IsAdded()
    {
        var snapshot = Snapshot(KnownAgents.Pi);

        var plan = SyncPlanner.Plan("pi", snapshot, [Entry(Server("files"))], new Dictionary<string, string>(), NoKeelRun);

        var change = Assert.Single(plan.Changes);
        Assert.Equal(ChangeKind.Add, change.Kind);
        Assert.True(plan.HasChanges);
    }

    [Fact]
    public void Plan_AgentAlreadyMatches_NoChange()
    {
        var snapshot = Snapshot(KnownAgents.Pi, Server("files"));

        var plan = SyncPlanner.Plan("pi", snapshot, [Entry(Server("files"))], new Dictionary<string, string>(), NoKeelRun);

        Assert.Empty(plan.Changes);
        Assert.False(plan.HasChanges);
        Assert.Equal(Server("files").DefinitionKey(), plan.WrittenAfter["files"]);
    }

    [Fact]
    public void Plan_AgentEditedSinceLastWrite_IsConflict()
    {
        var written = new Dictionary<string, string> { ["files"] = Server("files").DefinitionKey() };
        var snapshot = Snapshot(KnownAgents.Pi, Server("files", "edited-by-hand"));

        var plan = SyncPlanner.Plan("pi", snapshot, [Entry(Server("files", "from-catalog"))], written, NoKeelRun);

        Assert.Empty(plan.Changes);
        Assert.Equal("files", Assert.Single(plan.Conflicts).Name);
    }

    [Fact]
    public void Plan_CatalogChangedAgentUntouched_IsUpdate()
    {
        var written = new Dictionary<string, string> { ["files"] = Server("files").DefinitionKey() };
        var snapshot = Snapshot(KnownAgents.Pi, Server("files"));

        var plan = SyncPlanner.Plan("pi", snapshot, [Entry(Server("files", "new"))], written, NoKeelRun);

        Assert.Equal(ChangeKind.Update, Assert.Single(plan.Changes).Kind);
    }

    [Fact]
    public void Plan_Force_OverwritesConflict()
    {
        var snapshot = Snapshot(KnownAgents.Pi, Server("files", "edited-by-hand"));

        var plan = SyncPlanner.Plan("pi", snapshot, [Entry(Server("files", "from-catalog"))], new Dictionary<string, string>(), NoKeelRun, force: true);

        Assert.Empty(plan.Conflicts);
        Assert.Equal(ChangeKind.Update, Assert.Single(plan.Changes).Kind);
    }

    [Fact]
    public void Plan_OverwriteOneServer_ResolvesOnlyThatConflict()
    {
        var snapshot = Snapshot(KnownAgents.Pi, Server("files", "edited-by-hand"), Server("docs", "edited-by-hand"));
        CatalogServer[] desired = [Entry(Server("files", "from-catalog")), Entry(Server("docs", "from-catalog"))];

        var plan = SyncPlanner.Plan("pi", snapshot, desired, new Dictionary<string, string>(), NoKeelRun,
            overwrite: new HashSet<string> { "files" });

        Assert.Equal("files", Assert.Single(plan.Changes).Name);
        var conflict = Assert.Single(plan.Conflicts);
        Assert.Equal(("docs", ConflictKind.DefinedDifferently), (conflict.Name, conflict.Kind));
        Assert.NotNull(conflict.CatalogVersion);
    }

    [Fact]
    public void Plan_RemovedFromCatalog_RemovesOnlyWhatAgentKeelWrote()
    {
        var written = new Dictionary<string, string> { ["files"] = Server("files").DefinitionKey() };
        var snapshot = Snapshot(KnownAgents.Pi, Server("files"), Server("hand-made"));

        var plan = SyncPlanner.Plan("pi", snapshot, [], written, NoKeelRun);

        var change = Assert.Single(plan.Changes);
        Assert.Equal(("files", ChangeKind.Remove), (change.Name, change.Kind));
        Assert.DoesNotContain("files", plan.WrittenAfter.Keys);
    }

    [Fact]
    public void Plan_ExcludedAgent_GetsNothing()
    {
        var entry = Entry(Server("files")) with { Exclude = ["pi"] };

        var plan = SyncPlanner.Plan("pi", Snapshot(KnownAgents.Pi), [entry], new Dictionary<string, string>(), NoKeelRun);

        Assert.Empty(plan.Changes);
    }

    [Fact]
    public void Plan_VaultSecretWithoutKeelRun_IsSkipped()
    {
        var server = Server("files") with { Env = new Dictionary<string, string> { ["TOKEN"] = "vault:files/TOKEN" } };

        var plan = SyncPlanner.Plan("pi", Snapshot(KnownAgents.Pi), [Entry(server)], new Dictionary<string, string>(), NoKeelRun);

        Assert.Empty(plan.Changes);
        Assert.Single(plan.Skipped);
    }

    [Fact]
    public void Plan_VaultSecretWithKeelRun_StartsThroughLauncher()
    {
        var server = Server("files") with { Env = new Dictionary<string, string> { ["TOKEN"] = "vault:files/TOKEN" } };

        var plan = SyncPlanner.Plan("pi", Snapshot(KnownAgents.Pi), [Entry(server)], new Dictionary<string, string>(), new SecretDelivery("/opt/keel-run", TestData.Linux()));

        var after = Assert.Single(plan.Changes).After!;
        Assert.Equal("/opt/keel-run", after.Command);
        Assert.Equal(["files"], after.Args);
        Assert.Empty(after.Env);
    }

    [Theory]
    [InlineData(HostPlatform.Linux, false, true)]
    [InlineData(HostPlatform.Linux, true, true)]
    [InlineData(HostPlatform.MacOS, false, false)]
    [InlineData(HostPlatform.Windows, false, false)]
    public void Plan_CodexLauncher_ForwardsTheSessionBusOnLinux(HostPlatform platform, bool remote, bool forwardsBus)
    {
        var env = platform switch
        {
            HostPlatform.MacOS => TestData.Mac(),
            HostPlatform.Windows => TestData.Windows(),
            _ => TestData.Linux(),
        };
        var server = TestData.VaultServer(remote);
        var plan = SyncPlanner.Plan("codex", Snapshot(KnownAgents.Codex), [Entry(server)],
            new Dictionary<string, string>(), new SecretDelivery("/opt/keel-run", env));

        var config = KnownAgents.Codex.Format.Write(null, [Assert.Single(plan.Changes).After!], []);

        Assert.Equal(forwardsBus, config.Contains("env_vars = [\"DBUS_SESSION_BUS_ADDRESS\"]", StringComparison.Ordinal));
        Assert.DoesNotContain("vault:", config, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HostPlatform.Linux, false, true)]
    [InlineData(HostPlatform.Linux, true, true)]
    [InlineData(HostPlatform.MacOS, false, false)]
    [InlineData(HostPlatform.Windows, false, false)]
    public void Plan_GrokVaultServers_ForwardSessionBusOnLinux(HostPlatform platform, bool remote, bool forwardsBus)
    {
        var env = platform switch
        {
            HostPlatform.MacOS => TestData.Mac(),
            HostPlatform.Windows => TestData.Windows(),
            _ => TestData.Linux(("DBUS_SESSION_BUS_ADDRESS", "unix:path=/run/user/1000/bus"), ("XDG_RUNTIME_DIR", "/run/user/1000")),
        };
        var server = TestData.VaultServer(remote);
        var plan = SyncPlanner.Plan("grok", Snapshot(KnownAgents.Grok), [Entry(server)],
            new Dictionary<string, string>(), new SecretDelivery("/opt/keel-run", env));

        var config = KnownAgents.Grok.Format.Write(null, [Assert.Single(plan.Changes).After!], []);

        var launcher = Assert.Single(KnownAgents.Grok.Format.Read(config));
        Assert.Equal("/opt/keel-run", launcher.Command);
        Assert.Equal([server.Name], launcher.Args);
        Assert.Equal(forwardsBus, config.Contains("DBUS_SESSION_BUS_ADDRESS = \"${DBUS_SESSION_BUS_ADDRESS:-unix:path=/run/user/1000/bus}\"", StringComparison.Ordinal));
        Assert.Equal(forwardsBus, config.Contains("XDG_RUNTIME_DIR = \"${XDG_RUNTIME_DIR:-/run/user/1000}\"", StringComparison.Ordinal));
        Assert.DoesNotContain("vault:", config, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HostPlatform.Linux, true)]
    [InlineData(HostPlatform.MacOS, false)]
    [InlineData(HostPlatform.Windows, false)]
    public void Plan_VibeLauncher_PassesSessionBusLiterallyOnLinux(HostPlatform platform, bool passesBus)
    {
        var env = platform switch
        {
            HostPlatform.MacOS => TestData.Mac(),
            HostPlatform.Windows => TestData.Windows(),
            _ => TestData.Linux(("DBUS_SESSION_BUS_ADDRESS", "unix:path=/run/user/1000/bus"), ("XDG_RUNTIME_DIR", "/run/user/1000")),
        };
        var server = TestData.VaultServer(remote: false);
        var plan = SyncPlanner.Plan("vibe", Snapshot(KnownAgents.Vibe), [Entry(server)],
            new Dictionary<string, string>(), new SecretDelivery("/opt/keel-run", env));

        var config = KnownAgents.Vibe.Format.Write(null, [Assert.Single(plan.Changes).After!], []);

        Assert.Equal(passesBus, config.Contains("DBUS_SESSION_BUS_ADDRESS = \"unix:path=/run/user/1000/bus\"", StringComparison.Ordinal));
        Assert.DoesNotContain("vault:", config, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("claude-code")]
    [InlineData("codex")]
    [InlineData("opencode")]
    [InlineData("grok")]
    public void Plan_OAuthServerWrittenByAgentKeel_StaysInSync(string agentId)
    {
        var agent = KnownAgents.All.Single(a => a.Id == agentId);
        var entry = Entry(TestData.HttpServer() with { Headers = new Dictionary<string, string>(), UsesOAuth = true });
        var first = SyncPlanner.Plan(agentId, Snapshot(agent), [entry], new Dictionary<string, string>(), NoKeelRun);

        var second = SyncPlanner.Plan(agentId, Snapshot(agent, Assert.Single(first.Changes).After!), [entry], first.WrittenAfter, NoKeelRun);

        Assert.Empty(second.Conflicts);
        Assert.Empty(second.Changes);
    }

    [Fact]
    public void CatalogStore_SerializeThenParse_RoundTrips()
    {
        var entry = new CatalogServer
        {
            Server = new McpServer
            {
                Name = "tickets",
                Transport = McpTransport.Http,
                Url = "https://tickets.example.org/mcp",
                Headers = new Dictionary<string, string> { ["Authorization"] = "vault:tickets/TOKEN" },
                UsesOAuth = true,
            },
            Exclude = ["claude-desktop"],
            Description = "Ticket system",
        };

        var parsed = CatalogStore.Parse("tickets", "common", CatalogStore.Serialize(entry));

        Assert.Equal(entry.Server.DefinitionKey(), parsed.Server.DefinitionKey());
        Assert.True(parsed.Server.UsesOAuth);
        Assert.Equal(entry.Exclude, parsed.Exclude);
        Assert.Equal(entry.Description, parsed.Description);
    }

    [Fact]
    public void Import_NameNoFileCanHave_GetsACleanNameAndIsNotImportedTwice()
    {
        var snapshot = Snapshot(KnownAgents.Pi, Server("@example/files"), Server("brave search"));

        var imported = Importer.Import([snapshot], []);
        var again = Importer.Import([snapshot], imported.Select(s => s.Name).ToList());

        Assert.Equal(["brave search", "example-files"], imported.Select(s => s.Name).Order());
        Assert.Empty(again);
    }

    [Fact]
    public void Import_ServerSwitchedOffEverywhere_StaysOff()
    {
        var off = Server("files") with { Enabled = false };
        var snapshot = Snapshot(KnownAgents.Pi, off);

        var imported = Importer.Import([snapshot], []);

        Assert.False(Assert.Single(imported).Server.Enabled);
    }
}
