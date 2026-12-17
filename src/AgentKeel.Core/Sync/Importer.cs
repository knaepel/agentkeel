using AgentKeel.Core.Agents;
using AgentKeel.Core.Catalog;
using AgentKeel.Core.Matrix;
using AgentKeel.Core.Mcp;

namespace AgentKeel.Core.Sync;

/// <summary>Stores a secret in the vault and returns its reference (<c>vault:server/NAME</c>).</summary>
public delegate string SecretSink(string server, string name, string value);

/// <summary>Builds catalog entries from what the agents already have.</summary>
public static class Importer
{
    /// <summary>
    /// One catalog entry per server not yet in the catalog, using the most common definition across agents
    /// (or the one from <paramref name="preferAgentId"/>). Secrets go to <paramref name="secrets"/> when given.
    /// Agents that do not have the server are excluded, so importing changes no agent file, unless
    /// <paramref name="everywhere"/> rolls every server out to every agent on the next sync.
    /// </summary>
    public static IReadOnlyList<CatalogServer> Import(
        IReadOnlyList<AgentSnapshot> snapshots,
        IReadOnlyCollection<string> existingNames,
        string? preferAgentId = null,
        SecretSink? secrets = null,
        bool everywhere = false)
    {
        var rows = McpMatrix.Build(snapshots);
        var result = new List<CatalogServer>();
        var taken = existingNames.ToHashSet(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            // An agent may name a server in a way no file can be named ("@scope/server"); the catalog gets a clean name.
            var name = Intake.ServerNames.FileSafe(row.Name);
            if (!taken.Add(name))
            {
                continue;
            }
            var preferred = row.Cells.FirstOrDefault(c => c.AgentId == preferAgentId && c.Server is not null)?.Server;
            // Switched off everywhere it exists → stays off; otherwise on.
            var enabled = row.Cells.Any(c => c.Server is { Enabled: true });
            var source = preferred ?? row.Reference;
            // Only some agents can name a client, so any of them is the place to find it.
            var client = source.OAuthClient ?? row.Cells.Select(c => c.Server?.OAuthClient).FirstOrDefault(c => c is not null);
            var server = source with { Name = name, Enabled = enabled, UsesOAuth = source.UsesOAuth || client is not null, OAuthClient = client };
            if (secrets is not null)
            {
                server = MoveSecrets(server, secrets);
            }

            var without = everywhere ? [] : row.Cells.Where(c => c.Server is null && c.State != CellState.Unsupported).Select(c => c.AgentId).ToList();
            result.Add(new CatalogServer { Server = server, Exclude = without });
        }
        return result;
    }

    public static McpServer MoveSecrets(McpServer server, SecretSink secrets) => server with
    {
        Env = server.Env.ToDictionary(p => p.Key, p => Secrets.LooksSecret(p.Key, p.Value) ? secrets(server.Name, p.Key, p.Value) : p.Value),
        Headers = server.Headers.ToDictionary(p => p.Key, p => Secrets.LooksSecret(p.Key, p.Value) ? secrets(server.Name, HeaderSecretName(p.Key), p.Value) : p.Value),
        // Connection strings with a password, e.g. postgresql://user:password@host/db, move as a whole argument.
        Args = server.Args.Select((a, i) => Secrets.ContainsSecret(a) ? secrets(server.Name, $"ARG{i + 1}", a) : a).ToList(),
    };

    private static string HeaderSecretName(string header) => "HEADER_" + header.ToUpperInvariant().Replace('-', '_');
}
