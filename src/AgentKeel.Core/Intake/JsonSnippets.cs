using System.Text.Json;
using System.Text.Json.Nodes;
using AgentKeel.Core.Mcp;

namespace AgentKeel.Core.Intake;

/// <summary>
/// JSON configuration snippets of every client: <c>mcpServers</c>, VS Code <c>servers</c> + <c>inputs</c>,
/// OpenCode <c>mcp</c>, Zed <c>context_servers</c>, a name-keyed fragment or a single entry.
/// </summary>
internal static class JsonSnippets
{
    private static readonly JsonDocumentOptions Lenient = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
    private static readonly string[] UrlKeys = ["url", "serverUrl", "httpUrl", "uri"];

    public static Recognition? Recognize(string text)
    {
        var trimmed = text.Trim().TrimEnd(';');
        if (trimmed.Length == 0 || trimmed[0] is not ('{' or '"'))
        {
            return null;
        }
        var root = Parse(trimmed) ?? Parse("{" + trimmed.TrimEnd(',') + "}");
        return root is null ? null : FromObject(root, null);
    }

    /// <summary>Drafts from a JSON object that is a whole config, a fragment or one entry.</summary>
    /// <param name="name">Name given outside the JSON, e.g. in a link's <c>name</c> parameter.</param>
    public static Recognition? FromObject(JsonObject root, string? name, SnippetKind entryKind = SnippetKind.ServerEntryJson, JsonArray? inputs = null)
    {
        if (root["mcpServers"] is JsonObject claude)
        {
            return Many(SnippetKind.McpServersJson, claude, null);
        }
        if (root["amp.mcpServers"] is JsonObject amp)
        {
            return Many(SnippetKind.McpServersJson, amp, null);
        }
        if (root["servers"] is JsonObject vscode)
        {
            return Many(SnippetKind.VsCodeJson, vscode, root["inputs"] as JsonArray);
        }
        if (root["mcp"] is JsonObject mcp)
        {
            if (mcp["servers"] is JsonObject nested)
            {
                var openCode = nested.Any(p => p.Value is JsonObject e && (e["command"] is JsonArray || Json.String(e, "type") is "local" or "remote"));
                return Many(openCode ? SnippetKind.OpenCodeJson : SnippetKind.VsCodeJson, nested, mcp["inputs"] as JsonArray);
            }
            return Many(SnippetKind.OpenCodeJson, mcp, null);
        }
        if (root["context_servers"] is JsonObject zed)
        {
            return Many(SnippetKind.ZedJson, zed, null);
        }
        if (root["mcp_servers"] is JsonObject codex)
        {
            return Many(SnippetKind.CodexToml, codex, null);
        }
        if (IsEntry(root))
        {
            var given = name ?? Json.String(root, "name");
            return Many(entryKind, new JsonObject(), inputs, (given, root));
        }
        if (root.Count > 0 && root.All(p => p.Value is JsonObject e && IsEntry(e)))
        {
            return Many(SnippetKind.McpServersJson, root, inputs);
        }
        return null;
    }

    public static JsonObject? Parse(string text)
    {
        try
        {
            return JsonNode.Parse(text, documentOptions: Lenient) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool IsEntry(JsonObject entry) =>
        entry.ContainsKey("command") || UrlKeys.Any(entry.ContainsKey) || entry.ContainsKey("cmd");

    private static Recognition? Many(SnippetKind kind, JsonObject servers, JsonArray? inputs, (string? Name, JsonObject Entry)? single = null)
    {
        var hints = InputHints(inputs);
        var entries = single is { } one
            ? [one]
            : servers.Where(p => p.Value is JsonObject e && IsEntry(e)).Select(p => ((string?)p.Key, (JsonObject)p.Value!)).ToList();
        var drafts = entries
            .Select(e => Entry(e.Item1, e.Item2) is { } server ? Drafts.Create(server, e.Item1 is null ? null : (NameOrigin?)NameOrigin.Given, hints) : null)
            .OfType<ServerDraft>()
            .ToList();
        return drafts.Count == 0 ? null : new Recognition { Kind = kind, Servers = drafts };
    }

    /// <summary>VS Code <c>inputs</c>: descriptions and the password flag for <c>${input:id}</c>.</summary>
    internal static Dictionary<string, PlaceholderHint> InputHints(JsonArray? inputs)
    {
        var hints = new Dictionary<string, PlaceholderHint>(StringComparer.Ordinal);
        foreach (var input in inputs?.OfType<JsonObject>() ?? [])
        {
            if (Json.String(input, "id") is { } id)
            {
                hints[id] = new PlaceholderHint(Json.String(input, "description"), Json.Bool(input, "password"));
            }
        }
        return hints;
    }

    /// <summary>One server entry in any client's dialect.</summary>
    public static McpServer? Entry(string? name, JsonObject entry)
    {
        var commandNode = entry["command"] ?? entry["cmd"];
        string? command = null;
        var args = new List<string>();
        var env = Json.Map(entry, "env").Concat(Json.Map(entry, "environment")).Concat(Json.Map(entry, "envs"))
            .GroupBy(p => p.Key).ToDictionary(g => g.Key, g => g.First().Value, StringComparer.Ordinal);

        switch (commandNode)
        {
            case JsonArray array: // OpenCode: one array with the program first
                var parts = array.Select(n => n?.GetValue<string>() ?? string.Empty).ToList();
                command = parts.FirstOrDefault();
                args.AddRange(parts.Skip(1));
                break;
            case JsonObject nested: // older Zed: { path, args, env }
                command = Json.String(nested, "path");
                args.AddRange(Json.Strings(nested, "args"));
                foreach (var (k, v) in Json.Map(nested, "env"))
                {
                    env[k] = v;
                }
                break;
            case JsonValue value when value.TryGetValue<string>(out var text):
                command = text;
                break;
        }
        args.AddRange(Json.Strings(entry, "args"));

        var urlKey = UrlKeys.FirstOrDefault(k => Json.String(entry, k) is not null);
        var url = urlKey is null ? null : Json.String(entry, urlKey);
        if (command is null && url is null)
        {
            return null;
        }

        var type = Json.String(entry, "type")?.ToLowerInvariant();
        var transport = command is not null && url is null ? McpTransport.Stdio : type switch
        {
            "sse" => McpTransport.Sse,
            "stdio" or "local" when command is not null => McpTransport.Stdio,
            _ => McpTransport.Http,
        };
        var headers = Json.Map(entry, "headers").Concat(Json.Map(entry, "http_headers"))
            .GroupBy(p => p.Key).ToDictionary(g => g.Key, g => g.First().Value, StringComparer.Ordinal);

        var server = new McpServer
        {
            Name = name ?? string.Empty,
            Transport = transport,
            Command = transport == McpTransport.Stdio ? command : null,
            Args = transport == McpTransport.Stdio ? args : [],
            Env = transport == McpTransport.Stdio ? env : new Dictionary<string, string>(),
            Url = transport == McpTransport.Stdio ? null : url,
            Headers = transport == McpTransport.Stdio ? new Dictionary<string, string>() : headers,
            Enabled = Json.Bool(entry, "disabled") is not true && Json.Bool(entry, "enabled") is not false,
        };
        return transport == McpTransport.Stdio ? CommandLines.Tidy(server) : server;
    }
}
