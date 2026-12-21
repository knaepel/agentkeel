using Tomlyn.Model;

namespace AgentKeel.Core.Mcp;

/// <summary>Grok CLI uses plain headers and marks only SSE servers with a transport type.</summary>
public sealed class GrokFormat : IMcpConfigFormat
{
    private static readonly HashSet<string> ManagedKeys = ["command", "args", "env", "url", "type", "headers", "enabled"];
    private static readonly HashSet<string> ManagedSubTables = ["env", "headers"];
    private const string Disabled = "disabled_mcp_servers";

    public AgentCapabilities Capabilities { get; } = new() { EnabledFlag = true, VariableReferences = false };

    public IReadOnlyList<McpServer> Read(string content)
    {
        var root = Toml.Parse(content);
        if (!root.TryGetValue("mcp_servers", out var section) || section is not TomlTable servers)
        {
            return [];
        }

        var disabled = Toml.Strings(root, Disabled);
        var result = new List<McpServer>();
        foreach (var (name, value) in servers)
        {
            if (value is not TomlTable entry)
            {
                continue;
            }

            var url = Toml.Text(entry, "url");
            result.Add(new McpServer
            {
                Name = name,
                Command = Toml.Text(entry, "command"),
                Args = Toml.Strings(entry, "args"),
                Env = Toml.Map(entry, "env"),
                Transport = url is null ? McpTransport.Stdio
                    : Toml.Text(entry, "type") == "sse" ? McpTransport.Sse : McpTransport.Http,
                Url = url,
                Headers = Toml.Map(entry, "headers"),
                Enabled = !disabled.Contains(name) && (!entry.TryGetValue("enabled", out var enabled) || enabled is not false),
            });
        }
        return result;
    }

    public string Write(string? content, IReadOnlyCollection<McpServer> upsert, IReadOnlyCollection<string> remove)
    {
        if (content is not null && content.Contains(Disabled, StringComparison.Ordinal))
        {
            var disabled = Toml.Strings(Toml.Parse(content), Disabled);
            var clear = upsert.Where(s => s.Enabled).Select(s => s.Name).Concat(remove).ToHashSet(StringComparer.Ordinal);
            if (disabled.Any(clear.Contains))
            {
                content = UpdateDisabled(content, disabled.Where(name => !clear.Contains(name)));
            }
        }
        return TomlServerWriter.Write(content, upsert, remove, ManagedKeys, ManagedSubTables, Section);
    }

    /// <summary>Grok's root disable list overrides even an explicit enabled flag.</summary>
    private static string UpdateDisabled(string content, IEnumerable<string> names)
    {
        var scanner = new TomlValueScanner();
        var offset = 0;
        foreach (var line in content.Split('\n'))
        {
            if (!scanner.IsOpen && line.TrimStart().StartsWith('['))
            {
                break;
            }
            if (!scanner.IsOpen && TomlServerWriter.KeyLine().Match(line).Groups[1].Value == Disabled)
            {
                scanner.Feed(line);
                if (!scanner.IsOpen)
                {
                    var end = line.LastIndexOf(']');
                    if (end >= 0 && !line[..end].Contains('#'))
                    {
                        return content[..offset] + Disabled + " = " + Toml.Array(names) + content[(offset + end + 1)..];
                    }
                }
                break;
            }
            scanner.Feed(line);
            offset += line.Length + 1;
        }
        throw new McpConfigException("Cannot safely update disabled_mcp_servers. Put the list on one line.");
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
            if (server.Env.Count > 0)
            {
                lines.Add($"env = {Toml.InlineTable(server.Env)}");
            }
        }
        else
        {
            lines.Add($"url = {Toml.String(server.Url ?? string.Empty)}");
            if (server.Transport == McpTransport.Sse)
            {
                lines.Add("type = \"sse\"");
            }
            if (server.Headers.Count > 0)
            {
                lines.Add($"headers = {Toml.InlineTable(server.Headers)}");
            }
        }
        lines.Add(server.Enabled ? "enabled = true" : "enabled = false");
        lines.AddRange(preserved.Select(line => line.TrimEnd('\r', '\n')));
        return string.Join("\n", lines);
    }
}
