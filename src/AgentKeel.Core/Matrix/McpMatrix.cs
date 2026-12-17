using AgentKeel.Core.Agents;
using AgentKeel.Core.Mcp;

namespace AgentKeel.Core.Matrix;

public enum CellState
{
    /// <summary>The agent does not have the server.</summary>
    Missing,

    /// <summary>The agent's definition matches the reference.</summary>
    Match,

    /// <summary>The agent has the server, defined differently from the reference.</summary>
    Differs,

    /// <summary>The agent has the server but switched it off.</summary>
    Disabled,

    /// <summary>The agent cannot express this server (e.g. remote in Claude Desktop, SSE in pi).</summary>
    Unsupported,

    /// <summary>The catalog keeps this server away from the agent on purpose (targets exclude it).</summary>
    Excluded,

    /// <summary>The server belongs to a group that goes to the projects in its folder only, not to the agent's user file.</summary>
    Projects,
}

public sealed record MatrixCell(string AgentId, CellState State, McpServer? Server);

/// <summary>One server across all agents.</summary>
/// <param name="Reference">The definition the cells are compared with: the catalog entry, or else the most common one.</param>
public sealed record MatrixRow(string Name, McpServer Reference, bool InCatalog, IReadOnlyList<MatrixCell> Cells)
{
    public bool HasDrift => Cells.Any(c => c.State == CellState.Differs) ||
        (InCatalog && Cells.Any(c => c.State == CellState.Missing));
}

public static class McpMatrix
{
    /// <param name="snapshots">The agents as read from disk, in column order.</param>
    /// <param name="catalog">Servers from the catalog, by name; they become the reference where present.</param>
    public static IReadOnlyList<MatrixRow> Build(
        IReadOnlyList<AgentSnapshot> snapshots,
        IReadOnlyDictionary<string, McpServer>? catalog = null,
        Func<AgentDefinition, McpServer, McpServer?>? render = null)
    {
        catalog ??= new Dictionary<string, McpServer>();
        var names = snapshots.SelectMany(s => s.Servers.Select(x => x.Name))
            .Concat(catalog.Keys)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.OrdinalIgnoreCase);

        return names.Select(name =>
        {
            var present = snapshots
                .Select(s => (s.Agent, Server: s.Servers.FirstOrDefault(x => x.Name == name)))
                .ToList();

            var inCatalog = catalog.TryGetValue(name, out var fromCatalog);
            var reference = fromCatalog ?? present
                .Where(p => p.Server is not null)
                .GroupBy(p => p.Server!.DefinitionKey())
                .OrderByDescending(g => g.Count())
                .First().First().Server!;

            var cells = present.Select(p =>
            {
                // What this agent should hold: the reference as delivered to it (e.g. via keel-run).
                var expected = inCatalog && render is not null ? render(p.Agent, reference) : reference;
                var state = p.Server switch
                {
                    null when expected is null || !p.Agent.Format.Capabilities.Supports(reference) => CellState.Unsupported,
                    null => CellState.Missing,
                    { Enabled: false } => CellState.Disabled,
                    var s when s.Satisfies(DeliverableTo(p.Agent, expected ?? reference)) => CellState.Match,
                    _ => CellState.Differs,
                };
                return new MatrixCell(p.Agent.Id, state, p.Server);
            }).ToList();

            return new MatrixRow(name, reference, inCatalog, cells);
        }).ToList();
    }

    private static McpServer DeliverableTo(AgentDefinition agent, McpServer server) =>
        agent.Format.Capabilities.PreRegisteredOAuthClient ? server : server with { OAuthClient = null };

    public static string Symbol(CellState state) => state switch
    {
        CellState.Match => "✓",
        CellState.Differs => "≠",
        CellState.Disabled => "off",
        CellState.Unsupported => "n/a",
        CellState.Excluded => "·",
        CellState.Projects => "proj",
        _ => "–",
    };
}
