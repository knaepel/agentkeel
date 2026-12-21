using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Tomlyn.Model;

namespace AgentKeel.Core.Mcp;

/// <summary>Replaces managed keys in the mcp_servers tables shared by Codex and Grok.</summary>
internal static partial class TomlServerWriter
{
    public static string Write(string? content, IReadOnlyCollection<McpServer> upsert, IReadOnlyCollection<string> remove,
        HashSet<string> managedKeys, HashSet<string> managedSubTables, Func<McpServer, List<string>, string> section)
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
                var rest = Unquote(header.Groups["rest"].Value.TrimStart('.').Trim());
                if (header.Groups["section"].Value == "mcp_servers" && touched.Contains(name))
                {
                    current = name;
                    subTable = rest.Length == 0 ? null : rest;
                    if (subTable is not null && !managedSubTables.Contains(subTable))
                    {
                        Preserve(preserved, name).Add(line);
                    }
                    continue;
                }
                current = null;
            }
            else if (line.TrimStart().StartsWith('['))
            {
                // A table without a dot, such as [tui] or [[profiles]], ends the server's section too.
                current = null;
            }

            if (current is null)
            {
                kept.Append(line);
                continue;
            }

            var key = AssignmentRoot().Match(line);
            keepContinuation = subTable is null
                ? !string.IsNullOrWhiteSpace(line) && (!key.Success || !managedKeys.Contains(Unquote(key.Groups[1].Value)))
                : !managedSubTables.Contains(subTable);
            if (keepContinuation)
            {
                Preserve(preserved, current).Add(line);
            }
        }

        var result = new StringBuilder(kept.ToString().TrimEnd());
        foreach (var server in upsert.OrderBy(s => s.Name, StringComparer.Ordinal))
        {
            result.Append(result.Length > 0 ? "\n\n" : string.Empty);
            result.Append(section(server, preserved.GetValueOrDefault(server.Name) ?? []));
        }

        var written = result.ToString().TrimEnd() + "\n";
        var root = Toml.Parse(written);
        if (root.TryGetValue("mcp_servers", out var value) && value is TomlTable servers &&
            remove.Except(upsert.Select(s => s.Name)).Any(servers.ContainsKey))
        {
            throw new McpConfigException("Cannot safely remove an MCP server outside a supported TOML table.");
        }
        return written;
    }

    /// <summary>Keeps unrelated options and updates only the registered client fields for this format.</summary>
    internal static string FinishSection(McpServer server, List<string> lines, List<string> preserved,
        string idKey, string portKey)
    {
        var preservedKeys = preserved.TakeWhile(l => !Header().IsMatch(l)).Select(l => l.TrimEnd('\r', '\n')).ToList();
        var preservedTables = preserved.SkipWhile(l => !Header().IsMatch(l)).Select(l => l.TrimEnd('\r', '\n')).ToList();
        if (server.OAuthClient is { } client && server.Transport != McpTransport.Stdio)
        {
            SetOAuthClient(server.Name, client, preservedKeys, preservedTables, idKey, portKey);
        }
        lines.AddRange(preservedKeys.Where(l => l.Trim().Length > 0));
        var tables = string.Join("\n", preservedTables).Trim();
        return string.Join("\n", lines) + (tables.Length > 0 ? "\n\n" + tables : string.Empty);
    }

    /// <summary>Puts the client into the server's <c>oauth</c> table and keeps the other keys of that table.</summary>
    private static void SetOAuthClient(string name, OAuthClient client, List<string> keys, List<string> tables,
        string idKey, string portKey)
    {
        if (keys.Any(l => AssignmentRoot().Match(l) is { Success: true } key && Unquote(key.Groups[1].Value) == "oauth"))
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
            if (KeyLine().Match(tables[i]) is { Success: true } key &&
                (key.Groups[1].Value == idKey || key.Groups[1].Value == portKey))
            {
                tables.RemoveAt(i--);
            }
        }

        List<string> managed = [$"{idKey} = {Toml.String(client.ClientId)}"];
        if (client.CallbackPort is { } port)
        {
            managed.Add(string.Create(CultureInfo.InvariantCulture, $"{portKey} = {port}"));
        }
        tables.InsertRange(header + 1, managed);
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

    [GeneratedRegex("""^\s*\[\s*(?<section>[A-Za-z0-9_-]+)\s*\.\s*(?<name>"(?:[^"\\]|\\.)*"|'[^']*'|[A-Za-z0-9_-]+)\s*(?<rest>(?:\.[^\]]+)?)\s*\]""")]
    internal static partial Regex Header();

    // A dotted assignment belongs to its first key. Dots inside quoted keys are literal.
    [GeneratedRegex("""^\s*("(?:[^"\\]|\\.)*"|'[^']*'|[A-Za-z0-9_-]+)\s*[.=]""")]
    private static partial Regex AssignmentRoot();

    [GeneratedRegex(@"^\s*([A-Za-z0-9_-]+)\s*=")]
    internal static partial Regex KeyLine();
}
