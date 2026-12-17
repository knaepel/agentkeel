using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Tomlyn.Model;

namespace AgentKeel.Core.Mcp;

/// <summary>
/// Mistral Vibe CLI: <c>[[mcp_servers]]</c> array-of-tables in <c>~/.vibe/config.toml</c>
/// (<c>VIBE_HOME</c> overrides the folder). Writing works on the text: only the blocks of
/// managed servers are replaced, so comments, other tables and keys AgentKeel does not
/// manage (timeouts, the auth sub-table) survive.
/// </summary>
public sealed partial class VibeFormat : IMcpConfigFormat
{
    private static readonly HashSet<string> ManagedKeys =
        ["name", "transport", "command", "args", "env", "url", "headers"];

    private static readonly HashSet<string> ManagedSubTables = ["env", "headers", "auth"];

    private static readonly HashSet<string> ManagedAuthKeys =
        ["type", "scopes", "client_id", "redirect_port", "api_key_env", "api_key_header", "api_key_format", "headers"];

    public AgentCapabilities Capabilities { get; } = new() { Sse = false, EnabledFlag = false, VariableReferences = false, PreRegisteredOAuthClient = true };

    public IReadOnlyList<McpServer> Read(string content)
    {
        var root = Toml.Parse(content);
        if (!root.TryGetValue("mcp_servers", out var section) || section is not TomlTableArray servers)
        {
            return [];
        }

        return servers
            .Select(Parse)
            .Where(s => s is not null)
            .Select(s => s!)
            .ToList();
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

        List<string>? block = null;
        string? blockName = null;
        void Flush()
        {
            if (block is null)
            {
                return;
            }
            if (blockName is not null && touched.Contains(blockName))
            {
                PreserveUnmanaged(block, blockName, preserved);
            }
            else
            {
                kept.Append(string.Concat(block));
            }
            block = null;
            blockName = null;
        }

        var scanner = new TomlValueScanner();
        foreach (var line in SplitLines(content))
        {
            var insideValue = scanner.IsOpen;
            scanner.Feed(line);
            if (insideValue)
            {
                // A line inside a value that spans lines is never a header.
                if (block is null)
                {
                    kept.Append(line);
                }
                else
                {
                    block.Add(line);
                }
                continue;
            }
            if (McpServersHeader().IsMatch(line))
            {
                Flush();
                block = [line];
                continue;
            }
            // A [mcp_servers.auth]-style sub-table belongs to the open block; any other header ends it.
            if (block is not null && AnyHeader().IsMatch(line) && !SubHeader().IsMatch(line))
            {
                Flush();
            }
            if (block is null)
            {
                kept.Append(line);
                continue;
            }
            block.Add(line);
            if (blockName is null && NameLine().Match(line) is { Success: true } nameLine)
            {
                blockName = Unquote(nameLine.Groups["value"].Value.Trim());
            }
        }
        Flush();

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

    /// <summary>Keeps the lines of a replaced block that AgentKeel does not manage: unknown keys and sub-tables such as auth.</summary>
    private static void PreserveUnmanaged(List<string> block, string name, Dictionary<string, List<string>> preserved)
    {
        var list = preserved.TryGetValue(name, out var existing) ? existing : preserved[name] = [];
        string? subTable = null;
        var scanner = new TomlValueScanner();
        var keepContinuation = false;
        foreach (var line in block.Skip(1)) // the [[mcp_servers]] header itself is dropped
        {
            var insideValue = scanner.IsOpen;
            scanner.Feed(line);
            if (insideValue)
            {
                if (keepContinuation)
                {
                    list.Add(line);
                }
                continue;
            }
            if (SubHeader().Match(line) is { Success: true } header)
            {
                subTable = header.Groups["name"].Value.Length > 0 ? Unquote(header.Groups["name"].Value) : null;
                if (subTable is null || subTable == "auth" || !ManagedSubTables.Contains(subTable))
                {
                    list.Add(line);
                }
                continue;
            }
            var key = KeyLine().Match(line);
            var comment = line.TrimStart().StartsWith('#');
            keepContinuation = subTable is null
                ? comment || (key.Success && !ManagedKeys.Contains(key.Groups[1].Value))
                : subTable == "auth"
                    ? comment || (key.Success && !ManagedAuthKeys.Contains(key.Groups[1].Value))
                    : !ManagedSubTables.Contains(subTable);
            if (keepContinuation)
            {
                list.Add(line);
            }
        }
    }

    private static string Section(McpServer server, List<string> preserved)
    {
        var lines = new List<string>
        {
            "[[mcp_servers]]",
            $"name = {Toml.String(server.Name)}",
        };
        string? bearerVariable = null;
        Dictionary<string, string> remainingHeaders = [];
        if (server.Transport == McpTransport.Stdio)
        {
            lines.Add("transport = \"stdio\"");
            lines.Add($"command = {Toml.String(server.Command ?? string.Empty)}");
            if (server.Args.Count > 0)
            {
                lines.Add($"args = {Toml.Array(server.Args)}");
            }
            if (server.Env.Count > 0)
            {
                lines.Add($"env = {Toml.InlineTable(server.Env)}");
            }
        }
        else
        {
            lines.Add($"transport = \"{(server.Transport == McpTransport.Sse ? "sse" : "streamable-http")}\"");
            lines.Add($"url = {Toml.String(server.Url ?? string.Empty)}");
            // Vibe does not expand ${VAR} in headers and forbids top-level headers next to an
            // explicit [auth] block: a Bearer reference becomes static auth with the variable
            // name (Vibe resolves it from its own environment), remaining headers move into
            // auth.headers. Without auth, plain top-level headers are accepted.
            var headers = new Dictionary<string, string>(server.Headers);
            if (headers.Remove("Authorization", out var authorization)
                && BearerReference().Match(authorization) is { Success: true } bearer)
            {
                bearerVariable = bearer.Groups[1].Value;
            }
            if (bearerVariable is null && !server.UsesOAuth && headers.Count > 0)
            {
                lines.Add($"headers = {Toml.InlineTable(headers)}");
            }
            remainingHeaders = headers;
        }

        // Keys must precede sub-tables in TOML: preserved keys first, then auth, then preserved tables.
        var preservedKeys = preserved.TakeWhile(l => !AnyHeader().IsMatch(l)).Select(l => l.TrimEnd('\r', '\n')).ToList();
        var preservedTables = preserved.SkipWhile(l => !AnyHeader().IsMatch(l)).Select(l => l.TrimEnd('\r', '\n')).ToList();
        lines.AddRange(preservedKeys.Where(l => l.Trim().Length > 0));

        List<string>? authLines = null;
        if (bearerVariable is not null)
        {
            authLines =
            [
                "type = \"static\"",
                $"api_key_env = {Toml.String(bearerVariable)}",
                "api_key_header = \"Authorization\"",
                "api_key_format = \"Bearer {token}\"",
            ];
            if (remainingHeaders.Count > 0)
            {
                authLines.Add($"headers = {Toml.InlineTable(remainingHeaders)}");
            }
        }
        else if (server.UsesOAuth)
        {
            authLines = ["type = \"oauth\"", "scopes = []"];
            if (server.OAuthClient is { } client)
            {
                authLines.Add($"client_id = {Toml.String(client.ClientId)}");
                if (client.CallbackPort is { } port)
                {
                    authLines.Add(string.Create(CultureInfo.InvariantCulture, $"redirect_port = {port}"));
                }
            }
        }

        var authHeader = preservedTables.FindIndex(l => SubHeader().Match(l) is { Success: true } m
            && (m.Groups["name"].Value.Length == 0 || Unquote(m.Groups["name"].Value) == "auth"));
        if (authLines is not null)
        {
            if (authHeader < 0)
            {
                if (preservedTables.Count > 0)
                {
                    preservedTables.Add(string.Empty);
                }
                authHeader = preservedTables.Count;
                preservedTables.Add("[mcp_servers.auth]");
            }
            for (var i = authHeader + 1; i < preservedTables.Count && !AnyHeader().IsMatch(preservedTables[i]); i++)
            {
                if (KeyLine().Match(preservedTables[i]) is { Success: true } key && ManagedAuthKeys.Contains(key.Groups[1].Value))
                {
                    preservedTables.RemoveAt(i--);
                }
            }
            preservedTables.InsertRange(authHeader + 1, authLines);
        }
        else if (authHeader >= 0)
        {
            var end = authHeader + 1;
            while (end < preservedTables.Count && !AnyHeader().IsMatch(preservedTables[end]))
            {
                end++;
            }
            preservedTables.RemoveRange(authHeader, end - authHeader);
        }

        var tables = string.Join("\n", preservedTables).Trim();
        return string.Join("\n", lines) + (tables.Length > 0 ? "\n\n" + tables : string.Empty);
    }

    private static McpServer? Parse(TomlTable entry)
    {
        var name = Toml.Text(entry, "name");
        if (name is null)
        {
            return null;
        }
        var url = Toml.Text(entry, "url");
        var transport = (Toml.Text(entry, "transport") ?? (url is null ? "stdio" : "streamable-http")).ToLowerInvariant() switch
        {
            "sse" => McpTransport.Sse,
            "http" or "streamable-http" => McpTransport.Http,
            _ => McpTransport.Stdio,
        };
        var headers = Toml.Map(entry, "headers");
        var usesOAuth = false;
        OAuthClient? oauthClient = null;
        if (entry.TryGetValue("auth", out var auth) && auth is TomlTable authTable)
        {
            var authType = Toml.Text(authTable, "type");
            if (authType == "oauth")
            {
                usesOAuth = true;
                if (Toml.Text(authTable, "client_id") is { } clientId)
                {
                    oauthClient = new OAuthClient(clientId, Toml.Number(authTable, "redirect_port"));
                }
            }
            else if (authType == "static")
            {
                foreach (var (header, value) in Toml.Map(authTable, "headers"))
                {
                    headers[header] = value;
                }
                if (Toml.Text(authTable, "api_key_env") is { } keyVar
                    && Toml.Text(authTable, "api_key_format") is { } format
                    && format.Contains("{token}", StringComparison.Ordinal))
                {
                    headers[Toml.Text(authTable, "api_key_header") ?? "Authorization"] =
                        format.Replace("{token}", "${" + keyVar + "}", StringComparison.Ordinal);
                }
            }
        }

        return new McpServer
        {
            Name = name,
            Transport = transport,
            Command = Toml.Text(entry, "command"),
            Args = Toml.Strings(entry, "args"),
            Env = Toml.Map(entry, "env"),
            Url = url,
            Headers = headers,
            UsesOAuth = usesOAuth,
            OAuthClient = oauthClient,
        };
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

    private static string Unquote(string value) =>
        value.Length >= 2 && (value[0] == '"' || value[0] == '\'') ? value[1..^1].Replace("\\\"", "\"", StringComparison.Ordinal) : value;

    [GeneratedRegex(@"^\s*\[\[\s*mcp_servers\s*\]\]\s*(#.*)?$")]
    private static partial Regex McpServersHeader();

    [GeneratedRegex(@"^\s*\[\[?[^\]]+\]?\]\s*(#.*)?$")]
    private static partial Regex AnyHeader();

    [GeneratedRegex("""^\s*\[\s*mcp_servers(?:\.(?<name>"(?:[^"\\]|\\.)*"|'[^']*'|[A-Za-z0-9_-]+))?\s*\]\s*(#.*)?$""")]
    private static partial Regex SubHeader();

    [GeneratedRegex(@"^\s*([A-Za-z0-9_-]+)\s*=")]
    private static partial Regex KeyLine();

    [GeneratedRegex(@"^\s*name\s*=\s*(?<value>.+)$")]
    private static partial Regex NameLine();

    [GeneratedRegex(@"^Bearer \$\{([A-Za-z_][A-Za-z0-9_]*)\}$")]
    private static partial Regex BearerReference();
}
