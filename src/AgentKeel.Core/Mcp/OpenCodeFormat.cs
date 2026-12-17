using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace AgentKeel.Core.Mcp;

/// <summary>
/// OpenCode 2: <c>mcp.servers</c>, <c>type: local|remote</c>, command as one array, <c>environment</c>,
/// <c>disabled</c>, <c>{env:VAR}</c>. OpenCode still folds server names directly under <c>mcp</c>
/// (the v1 shape) into <c>servers</c>, but writes the nested shape itself. AgentKeel reads both and
/// writes only <c>servers</c>, so a v1 entry is migrated and never left behind twice.
/// </summary>
public sealed partial class OpenCodeFormat : IMcpConfigFormat
{
    /// <summary>The keys OpenCode keeps under <c>mcp</c> itself; every other key there is a v1 server entry.</summary>
    private static readonly HashSet<string> McpKeys = ["servers", "timeout"];

    public AgentCapabilities Capabilities { get; } = new() { EnabledFlag = true, PreRegisteredOAuthClient = true };

    public IReadOnlyList<McpServer> Read(string content)
    {
        var root = Json.ParseObject(content);
        if (root["mcp"] is not JsonObject mcp)
        {
            return [];
        }

        var servers = Json.Entries(mcp, "servers").ToList();
        servers.AddRange(mcp
            .Where(p => p.Value is JsonObject && !McpKeys.Contains(p.Key))
            .Select(p => (Name: p.Key, Entry: (JsonObject)p.Value!)));
        return servers.Select(e => Parse(e.Name, e.Entry)).ToList();
    }

    public string Write(string? content, IReadOnlyCollection<McpServer> upsert, IReadOnlyCollection<string> remove)
    {
        var root = Json.ParseForWrite(content);
        if (root.Count == 0)
        {
            root["$schema"] = "https://opencode.ai/config.json";
        }
        var mcp = Json.Section(root, "mcp");
        var servers = Json.Section(mcp, "servers");

        foreach (var name in remove)
        {
            servers.Remove(name);
            if (!McpKeys.Contains(name))
            {
                mcp.Remove(name);
            }
        }

        foreach (var server in upsert)
        {
            var entry = servers[server.Name] as JsonObject ?? [];
            var stdio = server.Transport == McpTransport.Stdio;
            entry["type"] = stdio ? "local" : "remote";
            Json.Set(entry, "command", Json.Array([server.Command ?? string.Empty, .. server.Args.Select(ToOpenCode)]), stdio);
            Json.Set(entry, "environment", Json.Object(server.Env, ToOpenCode), stdio && server.Env.Count > 0);
            Json.Set(entry, "url", server.Url is null ? null : ToOpenCode(server.Url), !stdio);
            Json.Set(entry, "headers", Json.Object(server.Headers, ToOpenCode), !stdio && server.Headers.Count > 0);
            if (!stdio && server.OAuthClient is { } client)
            {
                var oauth = Json.Section(entry, "oauth");
                oauth["client_id"] = client.ClientId;
                Json.Set(oauth, "callback_port", client.CallbackPort is { } port ? JsonValue.Create(port) : null, true);
            }
            Json.Set(entry, "disabled", JsonValue.Create(true), !server.Enabled);
            servers[server.Name] = entry;
            if (!McpKeys.Contains(server.Name))
            {
                mcp.Remove(server.Name);
            }
        }

        return Json.Serialize(root);
    }

    private static McpServer Parse(string name, JsonObject entry)
    {
        var remote = Json.String(entry, "type") == "remote";
        var command = Json.Strings(entry, "command");

        return new McpServer
        {
            Name = name,
            Transport = remote ? McpTransport.Http : McpTransport.Stdio,
            Command = command.Count > 0 ? command[0] : null,
            Args = command.Skip(1).Select(FromOpenCode).ToList(),
            Env = Json.Map(entry, "environment", FromOpenCode),
            Url = Json.String(entry, "url") is { } url ? FromOpenCode(url) : null,
            Headers = Json.Map(entry, "headers", FromOpenCode),
            Enabled = !(Json.Bool(entry, "disabled") ?? false),
            UsesOAuth = entry["oauth"] is JsonObject,
            OAuthClient = entry["oauth"] is JsonObject oauth && Json.String(oauth, "client_id") is { } clientId
                ? new OAuthClient(clientId, Json.Int(oauth, "callback_port"))
                : null,
        };
    }

    internal static string FromOpenCode(string value) => OpenCodeReference().Replace(value, "${$1}");

    internal static string ToOpenCode(string value) => StandardReference().Replace(value, "{env:$1}");

    [GeneratedRegex(@"\{env:([A-Za-z_][A-Za-z0-9_]*)\}")]
    private static partial Regex OpenCodeReference();

    [GeneratedRegex(@"\$\{([A-Za-z_][A-Za-z0-9_]*)\}")]
    private static partial Regex StandardReference();
}
