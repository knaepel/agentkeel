using AgentKeel.Core.Mcp;

namespace AgentKeel.Core.Tests;

public class GrokFormatTests
{
    private readonly GrokFormat _format = new();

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
