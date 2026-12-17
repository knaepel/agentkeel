using System.Text;
using System.Text.RegularExpressions;
using AgentKeel.Core.Mcp;

namespace AgentKeel.Core.Catalog;

/// <summary>
/// Carries keys and tables AgentKeel does not know over when it rewrites a server file. The catalog is
/// shared by machines that may run different versions: a key a newer version wrote must survive a save
/// by an older one, and so must anything a person added by hand.
/// </summary>
internal static partial class CatalogUnknownKeys
{
    private static readonly HashSet<string> ManagedKeys = new(StringComparer.Ordinal)
    {
        "description", "transport", "command", "args", "url", "enabled", "oauth", "oauth_client_id", "oauth_callback_port",
        "env", "headers", "targets",
    };

    private static readonly HashSet<string> ManagedTargetKeys = new(StringComparer.Ordinal) { "include", "exclude" };

    public static string Carry(string previous, string fresh)
    {
        var root = new List<string>();
        var targets = new List<string>();
        var tables = new List<string>();
        Read(previous, root, targets, tables);
        if (root.Count + targets.Count + tables.Count == 0)
        {
            return fresh;
        }

        var lines = fresh.TrimEnd('\n').Split('\n').ToList();
        var firstTable = lines.FindIndex(l => l.StartsWith('['));
        var rootEnd = firstTable < 0 ? lines.Count : firstTable;
        while (rootEnd > 0 && lines[rootEnd - 1].Length == 0)
        {
            rootEnd--;
        }
        lines.InsertRange(rootEnd, root);

        var result = new StringBuilder().AppendJoin('\n', lines).Append('\n');
        if (targets.Count > 0)
        {
            // [targets] is the last table AgentKeel writes, so its unknown keys follow at the end.
            if (!lines.Contains("[targets]"))
            {
                result.Append("\n[targets]\n");
            }
            result.AppendJoin('\n', targets).Append('\n');
        }
        if (tables.Count > 0)
        {
            result.AppendJoin('\n', tables).Append('\n');
        }

        var carried = result.ToString();
        try
        {
            Toml.Parse(carried);
            return carried;
        }
        catch (McpConfigException)
        {
            return fresh; // rather lose an unknown key than write a file no machine can read
        }
    }

    private static void Read(string content, List<string> root, List<string> targets, List<string> tables)
    {
        var scanner = new TomlValueScanner();
        List<string>? into = null; // where the lines of the current statement go, if anywhere
        var table = string.Empty;
        var unknownTable = false;
        foreach (var line in content.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n'))
        {
            if (scanner.IsOpen)
            {
                scanner.Feed(line);
                into?.Add(line);
                continue;
            }
            scanner.Feed(line);
            var trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith('#'))
            {
                continue; // comments travel with CatalogComments
            }
            if (TableLine().Match(trimmed) is { Success: true } header)
            {
                table = header.Groups["name"].Value.Trim();
                unknownTable = !ManagedKeys.Contains(table.Split('.')[0].Trim());
                into = unknownTable ? tables : null;
                if (unknownTable)
                {
                    tables.Add(string.Empty);
                    tables.Add(trimmed);
                }
                continue;
            }
            var key = KeyLine().Match(trimmed) is { Success: true } match ? match.Groups["key"].Value.Trim('"', '\'') : null;
            into = unknownTable ? tables
                : key is null ? null
                : table.Length == 0 ? (ManagedKeys.Contains(key) ? null : root)
                : table == "targets" ? (ManagedTargetKeys.Contains(key) ? null : targets)
                : null;
            into?.Add(line);
        }
    }

    [GeneratedRegex(@"^\[\[?(?<name>[^\[\]]+)\]\]?\s*(#.*)?$")]
    private static partial Regex TableLine();

    [GeneratedRegex(@"^(?<key>[A-Za-z0-9_-]+|""[^""]+""|'[^']+')\s*[.=]")]
    private static partial Regex KeyLine();
}
