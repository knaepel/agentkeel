using AgentKeel.Core.Mcp;

namespace AgentKeel.Core.Tests;

public class GrokFormatTests
{
    private readonly GrokFormat _format = new();

    [Fact]
    public void Registered_client_uses_Grok_keys_and_preserves_redirect_host()
    {
        const string content = """
            [mcp_servers.docs]
            url = "https://example.org/mcp"
            [mcp_servers.docs.oauth]
            redirectHost = "localhost"
            scopes = ["read"]
            """;
        var written = _format.Write(content, [TestData.OAuthServer(TestData.Client())], []);

        Assert.Contains("clientId = \"example-mcp-client\"", written);
        Assert.Contains("callbackPort = 8975", written);
        Assert.Contains("redirectHost = \"localhost\"", written);
        Assert.Contains("scopes = [\"read\"]", written);
        Assert.Equal(TestData.Client(), Assert.Single(_format.Read(written)).OAuthClient);
    }

    [Fact]
    public void Legacy_client_overrides_the_table_and_blocks_ambiguous_updates()
    {
        const string content = """
            [mcp_servers.docs]
            url = "https://example.org/mcp"
            oauth_client_id = "legacy"
            [mcp_servers.docs.oauth]
            clientId = "ignored"
            callbackPort = 9000
            """;

        Assert.Equal(new OAuthClient("legacy"), Assert.Single(_format.Read(content)).OAuthClient);
        Assert.Throws<McpConfigException>(() => _format.Write(content, [TestData.OAuthServer(TestData.Client())], []));
    }

    [Theory]
    [InlineData("oauth = { clientId = \"old\" }")]
    [InlineData("oauth.clientId = \"old\"")]
    public void Inline_or_dotted_oauth_table_is_refused(string oauthLine)
    {
        var content = $"""
            [mcp_servers.docs]
            url = "https://example.org/mcp"
            {oauthLine}
            """;

        Assert.Throws<McpConfigException>(() => _format.Write(content, [TestData.OAuthServer(TestData.Client())], []));
    }

    [Fact]
    public void Reads_the_tables_written_by_grok_mcp_add()
    {
        var servers = _format.Read(TestData.GrokConfig);
        var docs = servers.Single(s => s.Name == "docs");
        Assert.Equal(McpTransport.Sse, docs.Transport);
        Assert.Equal("example", docs.Headers["X-Tenant"]);
        Assert.False(docs.Enabled);
        var files = servers.Single(s => s.Name == "files");
        Assert.Equal("fast", files.Env["MODE"]);
        Assert.Equal("files", Assert.Single(files.Args));
    }

    [Fact]
    public void Enabling_a_server_clears_only_its_own_disable_override()
    {
        var docs = TestData.HttpServer();
        var written = _format.Write(TestData.GrokConfig, [docs], []);
        Assert.Contains("disabled_mcp_servers = [\"other\"] # keep", written);
        Assert.Contains("startup_timeout_sec = 10", written);
        Assert.DoesNotContain("X-Tenant", written);
        Assert.DoesNotContain("http_headers", written);
        Assert.True(_format.Read(written).Single(s => s.Name == "docs").Satisfies(docs));
    }

    [Fact]
    public void Refuses_to_drop_comments_inside_a_disable_list()
    {
        const string content = "disabled_mcp_servers = [\n# local override\n\"docs\"]";
        Assert.Throws<McpConfigException>(() => _format.Write(content, [TestData.HttpServer()], []));
    }

    [Fact]
    public void Round_trips_stdio_and_disabled_sse()
    {
        var files = TestData.StdioServer();
        var docs = TestData.HttpServer() with { Transport = McpTransport.Sse, Enabled = false };
        var written = _format.Write(null, [files, docs], []);
        var servers = _format.Read(written);
        Assert.True(servers.Single(s => s.Name == "docs").Satisfies(docs));
        Assert.True(servers.Single(s => s.Name == "files").Satisfies(files));
    }
}
