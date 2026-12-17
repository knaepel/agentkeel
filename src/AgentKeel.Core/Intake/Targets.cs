using AgentKeel.Core.Agents;
using AgentKeel.Core.Catalog;
using AgentKeel.Core.Mcp;

namespace AgentKeel.Core.Intake;

/// <summary>Whether one installed agent can take a server, and if not, why.</summary>
public sealed record TargetInfo(string AgentId, string Name, bool Supported, string? Note);

/// <summary>A server an agent has that the catalog does not know yet: someone followed a README.</summary>
public sealed record DiscoveredServer(string AgentId, string AgentName, McpServer Server);

public static class Targets
{
    /// <summary>The agents that take part in sync, and whether each can run <paramref name="server"/>.</summary>
    public static IReadOnlyList<TargetInfo> For(KeelService service, McpServer server, IEnumerable<AgentSnapshot> snapshots)
    {
        var delivery = service.Delivery();
        return snapshots
            .Where(s => s.Detected.Installed && service.Syncs(s.Agent))
            .Select(s =>
            {
                var supported = delivery.Render(server, s.Agent).Server is not null;
                string? note = null;
                if (!supported)
                {
                    note = s.Agent.Id == "claude-desktop" && server.Transport != McpTransport.Stdio ? "connectors" : "unsupported";
                }
                else if (server.UsesOAuth && s.Agent.Id == "codex")
                {
                    note = "codex mcp login " + server.Name;
                }
                return new TargetInfo(s.Agent.Id, s.Agent.ShortName, supported, note);
            })
            .ToList();
    }

    /// <summary>Servers that agents have and the catalog does not, minus the ones the user chose to ignore.</summary>
    public static IReadOnlyList<DiscoveredServer> Discover(IEnumerable<AgentSnapshot> snapshots, CatalogLoadResult catalog, IReadOnlySet<string> ignored)
    {
        var known = catalog.Servers.Select(s => s.Name).ToHashSet(StringComparer.Ordinal);
        return snapshots
            .Where(s => s.Error is null && s.Detected.ConfigExists)
            .SelectMany(s => s.Servers.Select(server => new DiscoveredServer(s.Agent.Id, s.Agent.ShortName, server)))
            .Where(d => !known.Contains(d.Server.Name) && !ignored.Contains(Key(d)))
            .GroupBy(d => d.Server.Name, StringComparer.Ordinal)
            .Select(g => g.First())
            .ToList();
    }

    public static string Key(DiscoveredServer server) => server.AgentId + "/" + server.Server.Name;

    /// <summary>Discoveries the user dismissed, one <c>agent/server</c> per line in the local state folder.</summary>
    public static HashSet<string> LoadIgnored(KeelService service)
    {
        var file = IgnoredFile(service);
        return File.Exists(file)
            ? File.ReadAllLines(file).Where(l => l.Length > 0).ToHashSet(StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal);
    }

    public static void Ignore(KeelService service, DiscoveredServer server)
    {
        var ignored = LoadIgnored(service);
        ignored.Add(Key(server));
        var file = IgnoredFile(service);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllLines(file, ignored.Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// Takes a discovered server into the catalog. <paramref name="everywhere"/> rolls it out to every agent on the
    /// next sync; otherwise only the agent that has it keeps it.
    /// </summary>
    public static CatalogServer Adopt(KeelService service, IReadOnlyList<AgentSnapshot> snapshots, DiscoveredServer server, bool everywhere, Sync.SecretSink? secrets)
    {
        var snapshot = snapshots.First(s => s.Agent.Id == server.AgentId);
        var entry = service.Adopt(snapshot, server.Server.Name, secrets);
        if (!everywhere)
        {
            entry = entry with { Include = [server.AgentId] };
            service.Catalog!.Save(entry);
        }
        service.Baseline(snapshots, service.LoadCatalog());
        return entry;
    }

    private static string IgnoredFile(KeelService service) => service.Env.Combine(service.Paths.StateDirectory, "ignored-servers.txt");
}
