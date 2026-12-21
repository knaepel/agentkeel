using System.Globalization;
using System.Text.RegularExpressions;
using Tomlyn.Model;

namespace AgentKeel.Core.Mcp;

/// <summary>
/// Codex CLI and the ChatGPT desktop app: <c>[mcp_servers.&lt;name&gt;]</c> tables in <c>~/.codex/config.toml</c>.
/// Writing works on the text: only the sections of managed servers are replaced, so comments, other
/// tables and keys AgentKeel does not manage (timeouts, tool filters, OAuth) survive.
/// </summary>
public sealed partial class CodexFormat : IMcpConfigFormat
{
    private static readonly HashSet<string> ManagedKeys =
        ["command", "args", "env", "env_vars", "url", "http_headers", "env_http_headers", "bearer_token_env_var", "enabled"];

    private static readonly HashSet<string> ManagedSubTables = ["env", "http_headers", "env_http_headers"];

    public AgentCapabilities Capabilities { get; } = new() { Sse = false, EnabledFlag = true, PreRegisteredOAuthClient = true };

    public IReadOnlyList<McpServer> Read(string content)
    {
        var root = Toml.Parse(content);
        if (!root.TryGetValue("mcp_servers", out var section) || section is not TomlTable servers)
        {
            return [];
        }

        return servers.Where(p => p.Value is TomlTable).Select(p => Parse(p.Key, (TomlTable)p.Value)).ToList();
    }

    public string Write(string? content, IReadOnlyCollection<McpServer> upsert, IReadOnlyCollection<string> remove) =>
        TomlServerWriter.Write(content, upsert, remove, ManagedKeys, ManagedSubTables, Section);

    private static string Section(McpServer server, List<string> preserved)
    {
        var lines = new List<string> { $"[mcp_servers.{Toml.Key(server.Name)}]" };
        if (server.Transport == McpTransport.Stdio)
        {
            lines.Add($"command = {Toml.String(server.Command ?? string.Empty)}");
            if (server.Args.Count > 0)
            {
                lines.Add($"args = {Toml.Array(server.Args)}");
            }

            // Codex forwards named variables from its own environment; literal values go into env.
            var forwarded = server.Env.Where(p => p.Value == $"${{{p.Key}}}").Select(p => p.Key).ToList();
            var literal = server.Env.Where(p => !forwarded.Contains(p.Key)).ToDictionary(p => p.Key, p => p.Value);
            if (literal.Count > 0)
            {
                lines.Add($"env = {Toml.InlineTable(literal)}");
            }
            if (forwarded.Count > 0)
            {
                lines.Add($"env_vars = {Toml.Array(forwarded)}");
            }
        }
        else
        {
            lines.Add($"url = {Toml.String(server.Url ?? string.Empty)}");
            var literal = new Dictionary<string, string>();
            var fromEnv = new Dictionary<string, string>();
            foreach (var (name, value) in server.Headers)
            {
                if (name.Equals("Authorization", StringComparison.OrdinalIgnoreCase) && BearerReference().Match(value) is { Success: true } bearer)
                {
                    lines.Add($"bearer_token_env_var = {Toml.String(bearer.Groups[1].Value)}");
                }
                else if (WholeReference().Match(value) is { Success: true } reference)
                {
                    fromEnv[name] = reference.Groups[1].Value;
                }
                else
                {
                    literal[name] = value;
                }
            }
            if (literal.Count > 0)
            {
                lines.Add($"http_headers = {Toml.InlineTable(literal)}");
            }
            if (fromEnv.Count > 0)
            {
                lines.Add($"env_http_headers = {Toml.InlineTable(fromEnv)}");
            }
        }

        if (!server.Enabled)
        {
            lines.Add("enabled = false");
        }

        var preservedKeys = preserved.TakeWhile(l => !TomlServerWriter.Header().IsMatch(l)).Select(l => l.TrimEnd('\r', '\n')).ToList();
        var preservedTables = preserved.SkipWhile(l => !TomlServerWriter.Header().IsMatch(l)).Select(l => l.TrimEnd('\r', '\n')).ToList();
        if (server.OAuthClient is { } client && server.Transport != McpTransport.Stdio)
        {
            SetOAuthClient(server.Name, client, preservedKeys, preservedTables);
        }
        lines.AddRange(preservedKeys.Where(l => l.Trim().Length > 0));
        var tables = string.Join("\n", preservedTables).Trim();
        return string.Join("\n", lines) + (tables.Length > 0 ? "\n\n" + tables : string.Empty);
    }

    /// <summary>Puts the client into the server's <c>oauth</c> table and keeps the other keys of that table.</summary>
    private static void SetOAuthClient(string name, OAuthClient client, List<string> keys, List<string> tables)
    {
        if (keys.Any(l => TomlServerWriter.KeyLine().Match(l) is { Success: true } key && key.Groups[1].Value == "oauth"))
        {
            throw new McpConfigException($"Server '{name}' has an inline oauth table; AgentKeel only updates a [mcp_servers.{Toml.Key(name)}.oauth] table. Rewrite it by hand.");
        }

        var header = tables.FindIndex(l => TomlServerWriter.Header().Match(l) is { Success: true } match && match.Groups["rest"].Value.TrimStart('.').Trim() == "oauth");
        if (header < 0)
        {
            if (tables.Count > 0)
            {
                tables.Add(string.Empty);
            }
            header = tables.Count;
            tables.Add($"[mcp_servers.{Toml.Key(name)}.oauth]");
        }

        for (var i = header + 1; i < tables.Count && !tables[i].TrimStart().StartsWith('['); i++)
        {
            if (TomlServerWriter.KeyLine().Match(tables[i]) is { Success: true } key && key.Groups[1].Value is "client_id" or "callback_port")
            {
                tables.RemoveAt(i--);
            }
        }

        List<string> managed = [$"client_id = {Toml.String(client.ClientId)}"];
        if (client.CallbackPort is { } port)
        {
            managed.Add(string.Create(CultureInfo.InvariantCulture, $"callback_port = {port}"));
        }
        tables.InsertRange(header + 1, managed);
    }

    private static OAuthClient? ParseOAuthClient(TomlTable entry) =>
        entry.TryGetValue("oauth", out var value) && value is TomlTable oauth && Toml.Text(oauth, "client_id") is { } clientId
            ? new OAuthClient(clientId, Toml.Number(oauth, "callback_port"))
            : null;

    private static McpServer Parse(string name, TomlTable entry)
    {
        var url = Toml.Text(entry, "url");
        var headers = new Dictionary<string, string>(Toml.Map(entry, "http_headers"));
        if (Toml.Text(entry, "bearer_token_env_var") is { } tokenVar)
        {
            headers["Authorization"] = $"Bearer ${{{tokenVar}}}";
        }
        foreach (var (header, variable) in Toml.Map(entry, "env_http_headers"))
        {
            headers[header] = $"${{{variable}}}";
        }

        var env = Toml.Map(entry, "env");
        foreach (var variable in Toml.Strings(entry, "env_vars"))
        {
            env.TryAdd(variable, $"${{{variable}}}");
        }

        return new McpServer
        {
            Name = name,
            Transport = url is null ? McpTransport.Stdio : McpTransport.Http,
            Command = Toml.Text(entry, "command"),
            Args = Toml.Strings(entry, "args"),
            Env = env,
            Url = url,
            Headers = headers,
            Enabled = !entry.TryGetValue("enabled", out var enabled) || enabled is not false,
            UsesOAuth = entry.ContainsKey("oauth"),
            OAuthClient = ParseOAuthClient(entry),
        };
    }

    [GeneratedRegex(@"^Bearer \$\{([A-Za-z_][A-Za-z0-9_]*)\}$")]
    private static partial Regex BearerReference();

    [GeneratedRegex(@"^\$\{([A-Za-z_][A-Za-z0-9_]*)\}$")]
    private static partial Regex WholeReference();
}
