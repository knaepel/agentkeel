using System.Text.Json.Nodes;

namespace AgentKeel.Core.Doctor;

/// <summary>One way to exchange JSON-RPC messages with a server (stdio or streamable HTTP).</summary>
internal interface IMcpChannel : IAsyncDisposable
{
    /// <summary>Sends a request and returns its result.</summary>
    Task<JsonObject> RequestAsync(string method, JsonObject? parameters, CancellationToken ct);

    Task NotifyAsync(string method, CancellationToken ct);
}

/// <summary>What the handshake and the tool list revealed.</summary>
internal sealed record SessionInfo(
    string? ServerName,
    string? ServerVersion,
    string? ProtocolVersion,
    int ToolCount,
    int ToolTokens,
    bool Prompts,
    bool Resources);

/// <summary>The client side of an MCP session, reduced to what a health check needs.</summary>
internal static class McpSession
{
    public const string ProtocolVersion = "2025-06-18";

    /// <summary>Stops following <c>nextCursor</c> after this many pages, in case a server loops.</summary>
    private const int MaxPages = 100;

    public static JsonObject InitializeParams() => new()
    {
        ["protocolVersion"] = ProtocolVersion,
        ["capabilities"] = new JsonObject(),
        ["clientInfo"] = new JsonObject
        {
            ["name"] = "AgentKeel",
            ["version"] = typeof(McpSession).Assembly.GetName().Version?.ToString(3) ?? "0.0.0",
        },
    };

    public static async Task<SessionInfo> RunAsync(IMcpChannel channel, CancellationToken ct)
    {
        var init = await channel.RequestAsync("initialize", InitializeParams(), ct).ConfigureAwait(false);
        await channel.NotifyAsync("notifications/initialized", ct).ConfigureAwait(false);

        var capabilities = init["capabilities"] as JsonObject;
        var tools = new JsonArray();
        if (capabilities?["tools"] is not null)
        {
            string? cursor = null;
            for (var page = 0; page < MaxPages; page++)
            {
                var parameters = cursor is null ? null : new JsonObject { ["cursor"] = cursor };
                var result = await channel.RequestAsync("tools/list", parameters, ct).ConfigureAwait(false);
                AddTools(tools, result);
                cursor = Text(result, "nextCursor");
                if (string.IsNullOrEmpty(cursor))
                {
                    break;
                }
            }
        }

        var info = init["serverInfo"] as JsonObject;
        return new SessionInfo(
            info is null ? null : Text(info, "name"),
            info is null ? null : Text(info, "version"),
            Text(init, "protocolVersion"),
            tools.Count,
            EstimateTokens(tools),
            capabilities?["prompts"] is not null,
            capabilities?["resources"] is not null);
    }

    /// <summary>Appends the <c>tools</c> of one <c>tools/list</c> page.</summary>
    internal static void AddTools(JsonArray tools, JsonObject page)
    {
        if (page["tools"] is JsonArray list)
        {
            foreach (var tool in list)
            {
                tools.Add(tool?.DeepClone());
            }
        }
    }

    /// <summary>Rough token cost of a tool list: about four characters of JSON per token.</summary>
    internal static int EstimateTokens(JsonArray tools) => tools.Count == 0 ? 0 : (tools.ToJsonString().Length + 3) / 4;

    private static string? Text(JsonObject node, string key) =>
        node[key] is JsonValue value && value.TryGetValue<string>(out var s) ? s : null;
}
