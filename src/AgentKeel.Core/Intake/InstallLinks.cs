using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AgentKeel.Core.Mcp;

namespace AgentKeel.Core.Intake;

/// <summary>
/// One-click install links and badges: Cursor (base64), VS Code (three URL forms), Visual Studio, LM Studio,
/// Kiro and Goose. The links may sit anywhere in a pasted README excerpt.
/// </summary>
internal static partial class InstallLinks
{
    public static Recognition? Recognize(string text)
    {
        foreach (Match match in Link().Matches(text))
        {
            if (Decode(match.Value.TrimEnd('.', ',', ')')) is { } result)
            {
                return result;
            }
        }
        return null;
    }

    public static Recognition? Decode(string link)
    {
        if (!Uri.TryCreate(link, UriKind.Absolute, out var uri))
        {
            return null;
        }
        var scheme = uri.Scheme.ToLowerInvariant();
        var host = uri.Host.ToLowerInvariant();
        var query = link.IndexOf('?', StringComparison.Ordinal) is var q and >= 0 ? link[(q + 1)..] : string.Empty;
        var parameters = Parameters(query);

        // VS Code redirect wrapper: https://insiders.vscode.dev/redirect?url=<encoded vscode: link>
        if (host.EndsWith("vscode.dev", StringComparison.Ordinal) && uri.AbsolutePath.TrimEnd('/') == "/redirect"
            && First(parameters, "url") is { } inner)
        {
            return Decode(inner);
        }

        if (scheme is "vscode" or "vscode-insiders")
        {
            var path = link[(link.IndexOf(':', StringComparison.Ordinal) + 1)..];
            if (path.StartsWith("mcp/by-name/", StringComparison.Ordinal))
            {
                var name = Uri.UnescapeDataString(path["mcp/by-name/".Length..].Split('?')[0]);
                return new Recognition { Kind = SnippetKind.VsCodeLink, Source = new SourceReference(SourceKind.RegistryName, name) };
            }
            if (path.StartsWith("mcp/install", StringComparison.Ordinal))
            {
                return query.StartsWith("name=", StringComparison.Ordinal)
                    ? NamedConfig(SnippetKind.VsCodeLink, parameters, base64: false)
                    : WholeJson(SnippetKind.VsCodeLink, query);
            }
            return null;
        }
        if (host.EndsWith("vscode.dev", StringComparison.Ordinal) && uri.AbsolutePath.StartsWith("/redirect/mcp/install", StringComparison.Ordinal))
        {
            return NamedConfig(SnippetKind.VsCodeLink, parameters, base64: false);
        }
        if (host == "aka.ms" && uri.AbsolutePath.StartsWith("/vs/mcp-install", StringComparison.OrdinalIgnoreCase))
        {
            return WholeJson(SnippetKind.VisualStudioLink, query);
        }
        if (scheme == "cursor" && uri.AbsolutePath.Contains("mcp/install", StringComparison.Ordinal)
            || host.EndsWith("cursor.com", StringComparison.Ordinal) && uri.AbsolutePath.Contains("install-mcp", StringComparison.Ordinal))
        {
            return NamedConfig(SnippetKind.CursorLink, parameters, base64: true);
        }
        if (scheme == "lmstudio" || host.EndsWith("lmstudio.ai", StringComparison.Ordinal) && uri.AbsolutePath.Contains("install-mcp", StringComparison.Ordinal))
        {
            return NamedConfig(SnippetKind.LmStudioLink, parameters, base64: true);
        }
        if (host.EndsWith("kiro.dev", StringComparison.Ordinal) && uri.AbsolutePath.Contains("/mcp/add", StringComparison.Ordinal))
        {
            return NamedConfig(SnippetKind.KiroLink, parameters, base64: false);
        }
        if (scheme == "goose" || uri.AbsolutePath.EndsWith("/extension", StringComparison.Ordinal) && (parameters.ContainsKey("cmd") || parameters.ContainsKey("url")))
        {
            return Goose(parameters);
        }
        return null;
    }

    /// <summary><c>?name=x&amp;config=&lt;json or base64 json&gt;[&amp;inputs=&lt;json array&gt;]</c>.</summary>
    private static Recognition? NamedConfig(SnippetKind kind, Dictionary<string, List<string>> parameters, bool base64)
    {
        if (First(parameters, "config") is not { } config)
        {
            return null;
        }
        var json = base64 ? FromBase64(config) : config;
        if (json is null || JsonSnippets.Parse(json) is not { } entry)
        {
            return null;
        }
        var inputs = First(parameters, "inputs") is { } raw ? ParseArray(raw) : null;
        return JsonSnippets.FromObject(entry, First(parameters, "name"), kind, inputs);
    }

    /// <summary>The whole query is URL-encoded JSON with <c>name</c> inside (VS Code, Visual Studio).</summary>
    private static Recognition? WholeJson(SnippetKind kind, string query)
    {
        var json = Uri.UnescapeDataString(query);
        if (JsonSnippets.Parse(json) is not { } entry)
        {
            return null;
        }
        var inputs = entry["inputs"] as JsonArray;
        entry.Remove("inputs");
        entry.Remove("gallery");
        return JsonSnippets.FromObject(entry, Json.String(entry, "name"), kind, inputs);
    }

    /// <summary>Goose: <c>cmd</c>, repeated <c>arg</c>, <c>env=KEY=Description</c>, <c>url</c>, <c>header=K=V</c>, <c>name</c>.</summary>
    private static Recognition? Goose(Dictionary<string, List<string>> parameters)
    {
        var name = First(parameters, "name") ?? First(parameters, "id") ?? string.Empty;
        var hints = new Dictionary<string, PlaceholderHint>(StringComparer.Ordinal);
        McpServer server;
        if (First(parameters, "url") is { } url)
        {
            var headers = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var header in parameters.GetValueOrDefault("header") ?? [])
            {
                var eq = header.IndexOf('=', StringComparison.Ordinal);
                if (eq > 0)
                {
                    headers[header[..eq]] = header[(eq + 1)..];
                }
            }
            server = new McpServer { Name = name, Transport = McpTransport.Http, Url = url, Headers = headers };
        }
        else if (First(parameters, "cmd") is { } cmd)
        {
            var env = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var pair in parameters.GetValueOrDefault("env") ?? [])
            {
                var eq = pair.IndexOf('=', StringComparison.Ordinal);
                var key = eq > 0 ? pair[..eq] : pair;
                env[key] = string.Empty;
                if (eq > 0)
                {
                    hints[key] = new PlaceholderHint(pair[(eq + 1)..], null);
                }
            }
            server = CommandLines.Tidy(new McpServer { Name = name, Command = cmd, Args = parameters.GetValueOrDefault("arg") ?? [], Env = env });
        }
        else
        {
            return null;
        }
        var draft = Drafts.Create(server, name.Length > 0 ? NameOrigin.Given : null, hints);
        return new Recognition { Kind = SnippetKind.GooseLink, Servers = [draft] };
    }

    private static JsonArray? ParseArray(string json)
    {
        try
        {
            return JsonNode.Parse(json) as JsonArray;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    /// <summary>Query parameters without turning <c>+</c> into a space (base64 needs it).</summary>
    private static Dictionary<string, List<string>> Parameters(string query)
    {
        var result = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var part in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = part.IndexOf('=', StringComparison.Ordinal);
            var key = Uri.UnescapeDataString(eq < 0 ? part : part[..eq]);
            var value = eq < 0 ? string.Empty : Uri.UnescapeDataString(part[(eq + 1)..]);
            if (!result.TryGetValue(key, out var list))
            {
                result[key] = list = [];
            }
            list.Add(value);
        }
        return result;
    }

    private static string? First(Dictionary<string, List<string>> parameters, string key) =>
        parameters.TryGetValue(key, out var values) && values.Count > 0 ? values[0] : null;

    private static string? FromBase64(string value)
    {
        var clean = value.Trim().Replace(' ', '+').Replace('-', '+').Replace('_', '/');
        clean = clean.PadRight(clean.Length + (4 - clean.Length % 4) % 4, '=');
        try
        {
            return Encoding.UTF8.GetString(Convert.FromBase64String(clean));
        }
        catch (FormatException)
        {
            return null;
        }
    }

    [GeneratedRegex(@"(?:cursor|vscode|vscode-insiders|lmstudio|goose):(?://)?[^\s""'<>()\]]+|https?://[^\s""'<>()\]]+")]
    private static partial Regex Link();
}
