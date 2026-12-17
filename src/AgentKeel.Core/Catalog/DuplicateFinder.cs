using AgentKeel.Core.Mcp;

namespace AgentKeel.Core.Catalog;

/// <summary>Two catalog servers that are probably the same server twice.</summary>
public sealed record DuplicatePair(CatalogServer First, CatalogServer Second, bool SameTarget);

/// <summary>
/// Finds catalog servers that point at the same thing or whose names only differ by a suffix. Two servers
/// with different environment variables, headers or hosts are separate accounts or instances of one
/// program, set up that way on purpose, and are never reported.
/// </summary>
public static class DuplicateFinder
{
    private const int MinimumStemLength = 4;

    public static IReadOnlyList<DuplicatePair> Find(IReadOnlyList<CatalogServer> servers)
    {
        var pairs = new List<DuplicatePair>();
        for (var i = 0; i < servers.Count; i++)
        {
            for (var j = i + 1; j < servers.Count; j++)
            {
                var (a, b) = (servers[i], servers[j]);
                if (!SameInstance(a.Server, b.Server))
                {
                    continue;
                }
                var sameTarget = Target(a.Server) == Target(b.Server);
                if (sameTarget || SimilarNames(a.Name, b.Name))
                {
                    pairs.Add(new DuplicatePair(a, b, sameTarget));
                }
            }
        }
        return pairs;
    }

    /// <summary>What a server connects to: its URL, or its command and arguments.</summary>
    private static string Target(McpServer server) =>
        server.Transport == McpTransport.Stdio
            ? $"{server.Command} {string.Join(' ', server.Args)}".Trim()
            : (server.Url ?? string.Empty).TrimEnd('/').ToLowerInvariant();

    /// <summary>False when the settings say the two reach different accounts or instances.</summary>
    private static bool SameInstance(McpServer a, McpServer b)
    {
        // A local program and an address on the network have no settings in common to compare.
        if ((a.Transport == McpTransport.Stdio) != (b.Transport == McpTransport.Stdio))
        {
            return true;
        }
        return SameEntries(a.Env, b.Env) && SameEntries(a.Headers, b.Headers) && (Host(a) is not { } x || Host(b) is not { } y || x == y);
    }

    private static bool SameEntries(IReadOnlyDictionary<string, string> a, IReadOnlyDictionary<string, string> b) =>
        a.Count == b.Count && a.All(pair => b.TryGetValue(pair.Key, out var value) && value == pair.Value);

    private static string? Host(McpServer server) =>
        server.Transport != McpTransport.Stdio && Uri.TryCreate(server.Url, UriKind.Absolute, out var uri) ? uri.Host.ToLowerInvariant() : null;

    private static bool SimilarNames(string a, string b)
    {
        var (x, y) = (Stem(a), Stem(b));
        var shorter = x.Length <= y.Length ? x : y;
        var longer = x.Length <= y.Length ? y : x;
        return shorter.Length >= MinimumStemLength && longer.StartsWith(shorter, StringComparison.Ordinal);
    }

    private static string Stem(string name) => new(name.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
}
