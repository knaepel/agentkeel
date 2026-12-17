using AgentKeel.Core.Mcp;

namespace AgentKeel.Core.Sync;

/// <summary>Field-level differences and short summaries of server definitions, with secrets masked.</summary>
public static class ServerDiff
{
    /// <summary>One line per field that differs, as "field: before → after".</summary>
    public static IEnumerable<string> Describe(McpServer before, McpServer after)
    {
        var a = Secrets.Redact(before);
        var b = Secrets.Redact(after);
        if (a.Transport != b.Transport) yield return $"transport: {a.Transport} → {b.Transport}";
        if (a.Command != b.Command) yield return $"command: {a.Command} → {b.Command}";
        if (!a.Args.SequenceEqual(b.Args)) yield return $"args: {string.Join(' ', a.Args)} → {string.Join(' ', b.Args)}";
        if (a.Url != b.Url) yield return $"url: {a.Url} → {b.Url}";
        foreach (var key in a.Env.Keys.Union(b.Env.Keys).Order(StringComparer.Ordinal))
        {
            var x = a.Env.GetValueOrDefault(key);
            var y = b.Env.GetValueOrDefault(key);
            if (x != y) yield return $"env {key}: {x ?? "∅"} → {y ?? "∅"}";
        }
        foreach (var key in a.Headers.Keys.Union(b.Headers.Keys).Order(StringComparer.Ordinal))
        {
            var x = a.Headers.GetValueOrDefault(key);
            var y = b.Headers.GetValueOrDefault(key);
            if (x != y) yield return $"header {key}: {x ?? "∅"} → {y ?? "∅"}";
        }
        if (a.UsesOAuth != b.UsesOAuth) yield return $"oauth: {a.UsesOAuth} → {b.UsesOAuth}";
        if (a.OAuthClient != b.OAuthClient) yield return $"oauth client: {Client(a.OAuthClient)} → {Client(b.OAuthClient)}";
        if (a.Enabled != b.Enabled) yield return $"enabled: {a.Enabled} → {b.Enabled}";
    }

    /// <summary>A one-line summary: command or URL, variables, headers and the OAuth client.</summary>
    public static string Summarize(McpServer server)
    {
        var s = Secrets.Redact(server);
        var text = s.Transport == McpTransport.Stdio
            ? $"{s.Command} {string.Join(' ', s.Args)}".Trim()
            : $"{s.Transport.ToString().ToUpperInvariant()} {s.Url}";
        if (s.Env.Count > 0)
        {
            text += "  ·  env: " + string.Join(", ", s.Env.Select(p => $"{p.Key}={p.Value}"));
        }
        if (s.Headers.Count > 0)
        {
            text += "  ·  headers: " + string.Join(", ", s.Headers.Select(p => $"{p.Key}: {p.Value}"));
        }
        if (s.UsesOAuth)
        {
            text += "  ·  oauth" + (s.OAuthClient is null ? string.Empty : $" client {Client(s.OAuthClient)}");
        }
        return s.Enabled ? text : text + "  ·  off";
    }

    private static string Client(OAuthClient? client) =>
        client is null ? "∅" : client.CallbackPort is { } port ? $"{client.ClientId}:{port}" : client.ClientId;
}
