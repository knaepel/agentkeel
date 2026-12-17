using System.Text.Json.Nodes;

namespace AgentKeel.Core.Mcp;

/// <summary>
/// Gemini CLI <c>settings.json</c>: <c>mcpServers</c> without <c>type</c>; the URL key picks the transport,
/// <c>httpUrl</c> for streamable HTTP and <c>url</c> for SSE. Switching servers off lives in a separate file.
/// </summary>
public sealed class GeminiFormat : IMcpConfigFormat
{
    private const string RootKey = "mcpServers";

    public AgentCapabilities Capabilities { get; } = new();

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
            var stdio = server.Transport == McpTransport.Stdio;
            entry.Remove("type");
            Json.Set(entry, "command", server.Command, stdio);
            Json.Set(entry, "args", Json.Array(server.Args), stdio && server.Args.Count > 0);
            Json.Set(entry, "env", Json.Object(server.Env), stdio && server.Env.Count > 0);
            Json.Set(entry, "httpUrl", server.Url, server.Transport == McpTransport.Http);
            Json.Set(entry, "url", server.Url, server.Transport == McpTransport.Sse);
            Json.Set(entry, "headers", Json.Object(server.Headers), !stdio && server.Headers.Count > 0);
            servers[server.Name] = entry;
        }

        return Json.Serialize(root);
    }

    private static McpServer Parse(string name, JsonObject entry)
    {
        var httpUrl = Json.String(entry, "httpUrl");
        var url = Json.String(entry, "url");
        var transport = httpUrl is not null || Json.String(entry, "type") is "http" or "streamable-http"
            ? McpTransport.Http
            : url is not null ? McpTransport.Sse : McpTransport.Stdio;

        return new McpServer
        {
            Name = name,
            Transport = transport,
            Command = Json.String(entry, "command"),
            Args = Json.Strings(entry, "args"),
            Env = Json.Map(entry, "env"),
            Url = httpUrl ?? url,
            Headers = Json.Map(entry, "headers"),
            UsesOAuth = entry["oauth"] is JsonObject,
        };
    }
}
