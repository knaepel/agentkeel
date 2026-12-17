using System.Text.Json.Nodes;

namespace AgentKeel.Core.Mcp;

/// <summary>
/// Zed <c>settings.json</c> (JSONC): <c>context_servers</c>. Reads both the flat
/// <c>{command, args, env}</c> shape current Zed documents and the older nested
/// <c>{command: {path, args, env}}</c> shape; writes the flat one. Entries without a command or URL
/// belong to Zed extensions and are left alone.
/// </summary>
public sealed class ZedFormat : IMcpConfigFormat
{
    private const string RootKey = "context_servers";

    public AgentCapabilities Capabilities { get; } = new() { Sse = false, VariableReferences = false };

    public IReadOnlyList<McpServer> Read(string content) =>
        Json.Entries(Json.ParseObject(content), RootKey)
            .Select(e => Parse(e.Name, e.Entry))
            .OfType<McpServer>()
            .ToList();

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
            Json.Set(entry, "command", server.Command, stdio);
            Json.Set(entry, "args", Json.Array(server.Args), stdio);
            Json.Set(entry, "env", Json.Object(server.Env), stdio && server.Env.Count > 0);
            Json.Set(entry, "url", server.Url, !stdio);
            Json.Set(entry, "headers", Json.Object(server.Headers), !stdio && server.Headers.Count > 0);
            servers[server.Name] = entry;
        }

        return Json.Serialize(root);
    }

    private static McpServer? Parse(string name, JsonObject entry)
    {
        // Older Zed: "command": { "path": ..., "args": [...], "env": {...} }.
        var source = entry["command"] as JsonObject ?? entry;
        var command = entry["command"] is JsonObject nested ? Json.String(nested, "path") : Json.String(entry, "command");
        var url = Json.String(entry, "url");
        if (command is null && url is null)
        {
            return null;
        }

        return new McpServer
        {
            Name = name,
            Transport = command is null ? McpTransport.Http : McpTransport.Stdio,
            Command = command,
            Args = Json.Strings(source, "args"),
            Env = Json.Map(source, "env"),
            Url = command is null ? url : null,
            Headers = command is null ? Json.Map(entry, "headers") : new Dictionary<string, string>(),
            Enabled = Json.Bool(entry, "enabled") ?? true,
        };
    }
}
