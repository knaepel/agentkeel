using System.Globalization;
using System.Text;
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

    public string Write(string? content, IReadOnlyCollection<McpServer> upsert, IReadOnlyCollection<string> remove)
    {
        content ??= string.Empty;
        if (content.Length > 0)
        {
            Toml.Parse(content); // refuse to touch a file that is already broken
        }

        var touched = upsert.Select(s => s.Name).Concat(remove).ToHashSet(StringComparer.Ordinal);
        var kept = new StringBuilder();
        var preserved = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        string? current = null; // server whose section we are inside, if it is touched
        string? subTable = null;
        var scanner = new TomlValueScanner();
        var keepContinuation = false;
        foreach (var line in SplitLines(content))
        {
            if (scanner.IsOpen)
            {
                // Inside a value that spans lines: the line shares the fate of the key it belongs to.
                scanner.Feed(line);
                if (current is null)
                {
                    kept.Append(line);
                }
                else if (keepContinuation)
                {
                    Preserve(preserved, current).Add(line);
                }
                continue;
            }
            scanner.Feed(line);

            var header = Header().Match(line);
            if (header.Success)
            {
                var name = Unquote(header.Groups["name"].Value);
                var rest = header.Groups["rest"].Value.TrimStart('.');
                if (header.Groups["section"].Value == "mcp_servers" && touched.Contains(name))
                {
                    current = name;
                    subTable = rest.Length == 0 ? null : rest;
                    if (subTable is not null && !ManagedSubTables.Contains(subTable))
                    {
                        Preserve(preserved, name).Add(line);
                    }
                    continue;
                }
                current = null;
            }
            else if (AnyHeader().IsMatch(line))
            {
                // A table without a dot, such as [tui] or [[profiles]], ends the server's section too.
                current = null;
            }

            if (current is null)
            {
                kept.Append(line);
                continue;
            }

            var key = KeyLine().Match(line);
            var comment = line.TrimStart().StartsWith('#');
            keepContinuation = subTable is null
                ? comment || (key.Success && !ManagedKeys.Contains(key.Groups[1].Value))
                : !ManagedSubTables.Contains(subTable);
            if (keepContinuation)
            {
                Preserve(preserved, current).Add(line);
            }
        }

        var result = new StringBuilder(kept.ToString().TrimEnd());
        foreach (var server in upsert.OrderBy(s => s.Name, StringComparer.Ordinal))
        {
            result.Append(result.Length > 0 ? "\n\n" : string.Empty);
            result.Append(Section(server, preserved.GetValueOrDefault(server.Name) ?? []));
        }

        var written = result.ToString().TrimEnd() + "\n";
        Toml.Parse(written); // never hand back a file the agent could not read
        return written;
    }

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

        var preservedKeys = preserved.TakeWhile(l => !Header().IsMatch(l)).Select(l => l.TrimEnd('\r', '\n')).ToList();
        var preservedTables = preserved.SkipWhile(l => !Header().IsMatch(l)).Select(l => l.TrimEnd('\r', '\n')).ToList();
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
        if (keys.Any(l => KeyLine().Match(l) is { Success: true } key && key.Groups[1].Value == "oauth"))
        {
            throw new McpConfigException($"Server '{name}' has an inline oauth table; AgentKeel only updates a [mcp_servers.{Toml.Key(name)}.oauth] table. Rewrite it by hand.");
        }

        var header = tables.FindIndex(l => Header().Match(l) is { Success: true } match && match.Groups["rest"].Value.TrimStart('.').Trim() == "oauth");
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
            if (KeyLine().Match(tables[i]) is { Success: true } key && key.Groups[1].Value is "client_id" or "callback_port")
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

    private static List<string> Preserve(Dictionary<string, List<string>> preserved, string name)
    {
        if (!preserved.TryGetValue(name, out var list))
        {
            list = [];
            preserved[name] = list;
        }
        return list;
    }

    private static IEnumerable<string> SplitLines(string content)
    {
        var start = 0;
        for (var i = 0; i < content.Length; i++)
        {
            if (content[i] == '\n')
            {
                yield return content[start..(i + 1)];
                start = i + 1;
            }
        }
        if (start < content.Length)
        {
            yield return content[start..] + "\n";
        }
    }

    private static string Unquote(string name) =>
        name.Length >= 2 && (name[0] == '"' || name[0] == '\'') ? name[1..^1].Replace("\\\"", "\"", StringComparison.Ordinal) : name;

    [GeneratedRegex("""^\s*\[\s*(?<section>[A-Za-z0-9_-]+)\.(?<name>"(?:[^"\\]|\\.)*"|'[^']*'|[A-Za-z0-9_-]+)(?<rest>(?:\.[^\]]+)?)\s*\]""")]
    private static partial Regex Header();

    [GeneratedRegex(@"^\s*\[\[?[^\]]+\]\]?\s*(#.*)?$")]
    private static partial Regex AnyHeader();

    [GeneratedRegex(@"^\s*([A-Za-z0-9_-]+)\s*=")]
    private static partial Regex KeyLine();

    [GeneratedRegex(@"^Bearer \$\{([A-Za-z_][A-Za-z0-9_]*)\}$")]
    private static partial Regex BearerReference();

    [GeneratedRegex(@"^\$\{([A-Za-z_][A-Za-z0-9_]*)\}$")]
    private static partial Regex WholeReference();
}
