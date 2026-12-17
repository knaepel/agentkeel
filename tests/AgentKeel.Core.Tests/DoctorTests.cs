using System.Text;
using System.Text.Json.Nodes;
using AgentKeel.Core.Doctor;
using AgentKeel.Core.Mcp;

namespace AgentKeel.Core.Tests;

/// <summary>The doctor's protocol pieces, without network or real servers.</summary>
public class DoctorTests
{
    [Fact]
    public void Request_WithParams_IsJsonRpc20()
    {
        var json = JsonNode.Parse(JsonRpc.Request(7, "tools/list", new JsonObject { ["cursor"] = "c1" }))!;

        Assert.Equal("2.0", json["jsonrpc"]!.GetValue<string>());
        Assert.Equal(7, json["id"]!.GetValue<long>());
        Assert.Equal("c1", json["params"]!["cursor"]!.GetValue<string>());
    }

    [Fact]
    public void Notification_HasNoId()
    {
        var json = JsonNode.Parse(JsonRpc.Notification("notifications/initialized"))!.AsObject();

        Assert.False(json.ContainsKey("id"));
    }

    [Fact]
    public void ResultFor_MatchingId_ReturnsResult()
    {
        var message = JsonRpc.Parse("""{"jsonrpc":"2.0","id":3,"result":{"tools":[]}}""")!;

        Assert.NotNull(JsonRpc.ResultFor(message, 3));
    }

    [Fact]
    public void ResultFor_StringId_Matches()
    {
        var message = JsonRpc.Parse("""{"jsonrpc":"2.0","id":"3","result":{}}""")!;

        Assert.NotNull(JsonRpc.ResultFor(message, 3));
    }

    [Fact]
    public void ResultFor_OtherIdOrNotification_ReturnsNull()
    {
        var other = JsonRpc.Parse("""{"jsonrpc":"2.0","id":4,"result":{}}""")!;
        var notification = JsonRpc.Parse("""{"jsonrpc":"2.0","method":"notifications/message","params":{}}""")!;

        Assert.Null(JsonRpc.ResultFor(other, 3));
        Assert.Null(JsonRpc.ResultFor(notification, 3));
    }

    [Fact]
    public void ResultFor_Error_Throws()
    {
        var message = JsonRpc.Parse("""{"jsonrpc":"2.0","id":1,"error":{"code":-32602,"message":"Unsupported protocol version"}}""")!;

        var e = Assert.Throws<McpProtocolException>(() => JsonRpc.ResultFor(message, 1));

        Assert.Contains("Unsupported protocol version", e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_LogLine_ReturnsNull()
    {
        Assert.Null(JsonRpc.Parse("Server listening on stdio"));
    }

    [Fact]
    public void ReplyToServer_Ping_ReturnsEmptyResult()
    {
        var ping = JsonRpc.Parse("""{"jsonrpc":"2.0","id":"s1","method":"ping"}""")!;

        var reply = JsonNode.Parse(JsonRpc.ReplyToServer(ping))!;

        Assert.Equal("s1", reply["id"]!.GetValue<string>());
        Assert.NotNull(reply["result"]);
    }

    [Fact]
    public void ReplyToServer_UnknownMethod_ReturnsMethodNotFound()
    {
        var request = JsonRpc.Parse("""{"jsonrpc":"2.0","id":9,"method":"roots/list"}""")!;

        var reply = JsonNode.Parse(JsonRpc.ReplyToServer(request))!;

        Assert.Equal(-32601, reply["error"]!["code"]!.GetValue<int>());
    }

    [Fact]
    public async Task SseReader_SeveralEvents_YieldsMessageDataOnly()
    {
        const string stream = ": keep-alive\n\nevent: message\ndata: {\"a\":1}\n\nevent: endpoint\ndata: /messages\n\ndata: line one\ndata: line two\n\n";

        var events = await Collect(SseReader.ReadAsync(new StringReader(stream), TestContext.Current.CancellationToken));

        Assert.Equal(["{\"a\":1}", "line one\nline two"], events);
    }

    [Fact]
    public async Task SseReader_StreamEndsWithoutBlankLine_YieldsLastEvent()
    {
        var events = await Collect(SseReader.ReadAsync(new StringReader("data: last"), TestContext.Current.CancellationToken));

        Assert.Equal(["last"], events);
    }

    [Fact]
    public async Task ReadResult_SseResponse_FindsAnswerAfterNotifications()
    {
        const string body = "event: message\ndata: {\"jsonrpc\":\"2.0\",\"method\":\"notifications/progress\",\"params\":{}}\n\n" +
            "event: message\ndata: {\"jsonrpc\":\"2.0\",\"id\":2,\"result\":{\"tools\":[{\"name\":\"search\"}]}}\n\n";
        using var response = new HttpResponseMessage { Content = new StringContent(body, Encoding.UTF8, "text/event-stream") };

        var result = await HttpChannel.ReadResultAsync(response, 2, TestContext.Current.CancellationToken);

        Assert.Equal("search", result!["tools"]![0]!["name"]!.GetValue<string>());
    }

    [Fact]
    public async Task ReadResult_JsonResponse_ReturnsResult()
    {
        using var response = new HttpResponseMessage
        {
            Content = new StringContent("""{"jsonrpc":"2.0","id":1,"result":{"protocolVersion":"2025-06-18"}}""", Encoding.UTF8, "application/json"),
        };

        var result = await HttpChannel.ReadResultAsync(response, 1, TestContext.Current.CancellationToken);

        Assert.Equal("2025-06-18", result!["protocolVersion"]!.GetValue<string>());
    }

    [Fact]
    public void FindResult_Batch_PicksMatchingId()
    {
        var result = HttpChannel.FindResult("""[{"jsonrpc":"2.0","id":1,"result":{"n":1}},{"jsonrpc":"2.0","id":2,"result":{"n":2}}]""", 2);

        Assert.Equal(2, result!["n"]!.GetValue<int>());
    }

    [Fact]
    public void FindResult_InvalidJson_Throws()
    {
        Assert.Throws<McpProtocolException>(() => HttpChannel.FindResult("<html>", 1));
    }

    [Fact]
    public async Task RunSession_PagedTools_FollowsCursorAndCountsTokens()
    {
        var channel = new FakeChannel(
            """{"protocolVersion":"2025-06-18","capabilities":{"tools":{},"prompts":{}},"serverInfo":{"name":"example","version":"1.2.3"}}""",
            """{"tools":[{"name":"a","inputSchema":{"type":"object"}}],"nextCursor":"page2"}""",
            """{"tools":[{"name":"b","inputSchema":{"type":"object"}}]}""");

        var info = await McpSession.RunAsync(channel, TestContext.Current.CancellationToken);

        Assert.Equal(["initialize", "notifications/initialized", "tools/list", "tools/list"], channel.Calls);
        Assert.Equal("page2", channel.Params[3]!["cursor"]!.GetValue<string>());
        Assert.Equal(("example", "1.2.3", "2025-06-18"), (info.ServerName, info.ServerVersion, info.ProtocolVersion));
        Assert.Equal(2, info.ToolCount);
        Assert.True(info.ToolTokens > 0);
        Assert.True(info.Prompts);
        Assert.False(info.Resources);
    }

    [Fact]
    public async Task RunSession_InitializeParams_AnnounceAgentKeelAndProtocol()
    {
        var channel = new FakeChannel("""{"protocolVersion":"2025-06-18","capabilities":{}}""");

        await McpSession.RunAsync(channel, TestContext.Current.CancellationToken);

        var init = channel.Params[0]!;
        Assert.Equal("2025-06-18", init["protocolVersion"]!.GetValue<string>());
        Assert.Equal("AgentKeel", init["clientInfo"]!["name"]!.GetValue<string>());
    }

    [Fact]
    public async Task RunSession_NoToolsCapability_SkipsToolsList()
    {
        var channel = new FakeChannel("""{"protocolVersion":"2025-06-18","capabilities":{"resources":{}}}""");

        var info = await McpSession.RunAsync(channel, TestContext.Current.CancellationToken);

        Assert.DoesNotContain("tools/list", channel.Calls);
        Assert.Equal(0, info.ToolCount);
        Assert.True(info.Resources);
    }

    [Fact]
    public void EstimateTokens_IsJsonLengthOverFour()
    {
        var tools = new JsonArray(new JsonObject { ["name"] = "abcdefgh" }); // [{"name":"abcdefgh"}] = 21 chars

        Assert.Equal(6, McpSession.EstimateTokens(tools));
    }

    [Fact]
    public void Expand_ReferencesAndDefaults_AreReplaced()
    {
        static string? Lookup(string name) => name == "TOKEN" ? "abc" : null;

        Assert.Equal("Bearer abc", CommandLine.Expand("Bearer ${TOKEN}", Lookup));
        Assert.Equal("port 8080", CommandLine.Expand("port ${PORT:-8080}", Lookup));
        Assert.Equal("x", CommandLine.Expand("x${MISSING}", Lookup));
    }

    [Fact]
    public void ResolveExecutable_WindowsBareName_SearchesPathWithPathExt()
    {
        var env = TestData.Windows(("PATH", @"C:\Windows;C:\Program Files\nodejs"), ("PATHEXT", ".COM;.EXE;.BAT;.CMD"));

        var resolved = CommandLine.ResolveExecutable("npx", env, path => path == @"C:\Program Files\nodejs\npx.cmd");

        Assert.Equal(@"C:\Program Files\nodejs\npx.cmd", resolved);
    }

    [Fact]
    public void ResolveExecutable_WindowsPathWithoutExtension_AddsExtension()
    {
        var env = TestData.Windows();

        var resolved = CommandLine.ResolveExecutable(@"C:\tools\server", env, path => path == @"C:\tools\server.exe");

        Assert.Equal(@"C:\tools\server.exe", resolved);
    }

    [Fact]
    public void ResolveExecutable_WindowsNotFound_ReturnsCommand()
    {
        var resolved = CommandLine.ResolveExecutable("uvx", TestData.Windows(("PATH", @"C:\bin")), _ => false);

        Assert.Equal("uvx", resolved);
    }

    [Fact]
    public void ResolveExecutable_Linux_LeavesLookupToTheSystem()
    {
        var resolved = CommandLine.ResolveExecutable("npx", TestData.Linux(("PATH", "/usr/bin")), _ => true);

        Assert.Equal("npx", resolved);
    }

    [Fact]
    public async Task Check_VaultReferenceWithoutResolver_NeedsVault()
    {
        var server = TestData.StdioServer() with { Env = new Dictionary<string, string> { ["API_TOKEN"] = "vault:files/API_TOKEN" } };

        var result = await McpDoctor.CheckAsync(server, TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);

        Assert.Equal(DoctorStatus.NeedsVault, result.Status);
    }

    [Fact]
    public async Task Check_ResolverStillLeavesVaultReference_NeedsVault()
    {
        var server = TestData.HttpServer() with { Headers = new Dictionary<string, string> { ["Authorization"] = "vault:docs/TOKEN" } };

        var result = await McpDoctor.CheckAsync(server, TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken, s => s);

        Assert.Equal(DoctorStatus.NeedsVault, result.Status);
    }

    [Fact]
    public async Task Check_LegacySse_IsUnsupported()
    {
        var result = await McpDoctor.CheckAsync(TestData.SseServer(), TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);

        Assert.Equal(DoctorStatus.Unsupported, result.Status);
    }

    [Fact]
    public async Task Check_MissingCommand_IsError()
    {
        var server = TestData.StdioServer() with { Command = "agentkeel-test-command-that-does-not-exist" };

        var result = await McpDoctor.CheckAsync(server, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.Equal(DoctorStatus.Error, result.Status);
    }

    [Fact]
    public async Task Check_HttpUnauthorized_NeedsAuth()
    {
        using var http = new HttpClient(new StatusHandler(System.Net.HttpStatusCode.Unauthorized));

        var result = await McpDoctor.CheckAsync(TestData.HttpServer(), TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken, http: http);

        Assert.Equal(DoctorStatus.NeedsAuth, result.Status);
    }

    [Fact]
    public async Task Check_HttpServer_SendsSessionIdAfterInitialize()
    {
        var handler = new McpHandler();
        using var http = new HttpClient(handler);

        var result = await McpDoctor.CheckAsync(TestData.HttpServer(), TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken, http: http);

        Assert.Equal(DoctorStatus.Ok, result.Status);
        Assert.Equal(1, result.ToolCount);
        Assert.All(handler.SessionIds.Skip(1), id => Assert.Equal("session-1", id));
    }

    private static async Task<List<string>> Collect(IAsyncEnumerable<string> source)
    {
        var list = new List<string>();
        await foreach (var item in source)
        {
            list.Add(item);
        }
        return list;
    }

    /// <summary>Answers requests in order with canned results and records what was sent.</summary>
    private sealed class FakeChannel(params string[] results) : IMcpChannel
    {
        private int _next;

        public List<string> Calls { get; } = [];

        public List<JsonObject?> Params { get; } = [];

        public Task<JsonObject> RequestAsync(string method, JsonObject? parameters, CancellationToken ct)
        {
            Calls.Add(method);
            Params.Add(parameters);
            return Task.FromResult(JsonNode.Parse(results[_next++])!.AsObject());
        }

        public Task NotifyAsync(string method, CancellationToken ct)
        {
            Calls.Add(method);
            Params.Add(null);
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class StatusHandler(System.Net.HttpStatusCode status) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(status));
    }

    /// <summary>A minimal streamable HTTP server in memory: JSON for initialize, SSE for tools/list.</summary>
    private sealed class McpHandler : HttpMessageHandler
    {
        public List<string?> SessionIds { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            SessionIds.Add(request.Headers.TryGetValues("Mcp-Session-Id", out var ids) ? ids.First() : null);
            if (request.Method == HttpMethod.Delete)
            {
                return new HttpResponseMessage(System.Net.HttpStatusCode.OK);
            }

            var message = JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!;
            var method = message["method"]!.GetValue<string>();
            var id = message["id"]?.GetValue<long>();
            if (id is null)
            {
                return new HttpResponseMessage(System.Net.HttpStatusCode.Accepted);
            }

            if (method == "initialize")
            {
                var response = new HttpResponseMessage
                {
                    Content = new StringContent(
                        "{\"jsonrpc\":\"2.0\",\"id\":" + id + ""","result":{"protocolVersion":"2025-06-18","capabilities":{"tools":{}},"serverInfo":{"name":"fake","version":"1"}}}""",
                        Encoding.UTF8,
                        "application/json"),
                };
                response.Headers.Add("Mcp-Session-Id", "session-1");
                return response;
            }

            return new HttpResponseMessage
            {
                Content = new StringContent(
                    "event: message\ndata: {\"jsonrpc\":\"2.0\",\"id\":" + id + ""","result":{"tools":[{"name":"echo"}]}}""" + "\n\n",
                    Encoding.UTF8,
                    "text/event-stream"),
            };
        }
    }
}
