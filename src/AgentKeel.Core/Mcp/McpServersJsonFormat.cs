using System.Text.Json.Nodes;

namespace AgentKeel.Core.Mcp;

/// <summary>
/// The widespread <c>mcpServers</c> shape used by Claude Code, Claude Desktop, pi, Cursor, Gemini CLI and others:
/// <c>command/args/env</c> for stdio, <c>type/url/headers</c> for remote servers.
/// </summary>
/// <param name="RootKey">Object that holds the servers, usually <c>mcpServers</c>.</param>
/// <param name="WriteType">Whether entries carry an explicit <c>type</c>.</param>
/// <param name="UrlKey">Key for the remote URL (<c>url</c>, Windsurf <c>serverUrl</c>, Gemini <c>httpUrl</c>).</param>
/// <param name="Dialect">Client-specific details; the default matches Claude Code.</param>
public sealed class McpServersJsonFormat(
    AgentCapabilities capabilities,
    string RootKey = "mcpServers",
    bool WriteType = true,
    string UrlKey = "url",
    JsonDialect? Dialect = null) : IMcpConfigFormat
{
    private static readonly string[] UrlKeys = ["url", "serverUrl", "httpUrl"];

    private readonly JsonDialect _dialect = Dialect ?? JsonDialect.Default;

    public AgentCapabilities Capabilities { get; } = capabilities;

    public IReadOnlyList<McpServer> Read(string content) =>
        Json.Entries(Json.ParseObject(content), RootKey).Select(e => Parse(e.Name, e.Entry)).ToList();

    public string Write(string? content, IReadOnlyCollection<McpServer> upsert, IReadOnlyCollection<string> remove)
    {
        var root = Json.ParseForWrite(content);
        var servers = Json.Section(root, RootKey);

        foreach (var name in remove)
        {
            servers.Remove(name);
        }

        foreach (var server in upsert)
        {
            var entry = servers[server.Name] as JsonObject ?? [];
            Fill(entry, server);
            servers[server.Name] = entry;
        }

        return Json.Serialize(root);
    }

    private void Fill(JsonObject entry, McpServer server)
    {
        var stdio = server.Transport == McpTransport.Stdio;
        var type = server.Transport switch
        {
            McpTransport.Sse => "sse",
            McpTransport.Http => _dialect.HttpType,
            _ => "stdio",
        };
        var to = _dialect.ToAgent;

        Json.Set(entry, "type", type, WriteType || server.Transport == McpTransport.Sse || (!stdio && _dialect.RemoteType));
        Json.Set(entry, "command", server.Command, stdio);
        Json.Set(entry, "args", Json.Array(to is null ? server.Args : server.Args.Select(to)), stdio && server.Args.Count > 0);
        Json.Set(entry, "env", Json.Object(server.Env, to), stdio && server.Env.Count > 0);
        foreach (var key in UrlKeys)
        {
            entry.Remove(key);
        }
        Json.Set(entry, UrlKey, server.Url is null || to is null ? server.Url : to(server.Url), !stdio);
        Json.Set(entry, "headers", Json.Object(server.Headers, to), !stdio && server.Headers.Count > 0);
        if (Capabilities.PreRegisteredOAuthClient && server.OAuthClient is { } client)
        {
            FillOAuthClient(Json.Section(entry, "oauth"), client);
        }
        if (_dialect.DisabledKey)
        {
            Json.Set(entry, "disabled", JsonValue.Create(true), !server.Enabled);
            entry.Remove("enabled");
        }
        else
        {
            Json.Set(entry, "enabled", JsonValue.Create(false), Capabilities.EnabledFlag && !server.Enabled);
            entry.Remove("disabled");
        }
    }

    private static void FillOAuthClient(JsonObject oauth, OAuthClient client)
    {
        oauth["clientId"] = client.ClientId;
        Json.Set(oauth, "callbackPort", client.CallbackPort is { } port ? JsonValue.Create(port) : null, true);
    }

    private static OAuthClient? ParseOAuthClient(JsonObject entry) =>
        entry["oauth"] is JsonObject oauth && Json.String(oauth, "clientId") is { } clientId
            ? new OAuthClient(clientId, Json.Int(oauth, "callbackPort"))
            : null;

    private McpServer Parse(string name, JsonObject entry)
    {
        var from = _dialect.FromAgent;
        var url = UrlKeys.Select(k => Json.String(entry, k)).FirstOrDefault(u => u is not null);
        var transport = Json.String(entry, "type") switch
        {
            "sse" => McpTransport.Sse,
            "http" or "streamable-http" or "streamableHttp" => McpTransport.Http,
            _ => url is null ? McpTransport.Stdio : _dialect.UrlWithoutType,
        };

        return new McpServer
        {
            Name = name,
            Transport = transport,
            Command = Json.String(entry, "command"),
            Args = from is null ? Json.Strings(entry, "args") : Json.Strings(entry, "args").Select(from).ToList(),
            Env = Json.Map(entry, "env", from),
            Url = url is null || from is null ? url : from(url),
            Headers = Json.Map(entry, "headers", from),
            Enabled = (Json.Bool(entry, "enabled") ?? true) && Json.Bool(entry, "disabled") is not true,
            UsesOAuth = entry["oauth"] is JsonObject,
            OAuthClient = Capabilities.PreRegisteredOAuthClient ? ParseOAuthClient(entry) : null,
        };
    }
}
