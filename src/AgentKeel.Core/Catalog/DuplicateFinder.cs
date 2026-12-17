using AgentKeel.Core.Mcp;

namespace AgentKeel.Core.Catalog;

/// <summary>Two catalog servers that are probably the same server twice.</summary>
public sealed record DuplicatePair(CatalogServer First, CatalogServer Second, bool SameTarget);

/// <summary>Finds catalog servers that point at the same thing or whose names only differ by a suffix.</summary>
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

    private static bool SimilarNames(string a, string b)
    {
        var (x, y) = (Stem(a), Stem(b));
        var shorter = x.Length <= y.Length ? x : y;
        var longer = x.Length <= y.Length ? y : x;
        return shorter.Length >= MinimumStemLength && longer.StartsWith(shorter, StringComparison.Ordinal);
    }

    private static string Stem(string name) => new(name.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
}
