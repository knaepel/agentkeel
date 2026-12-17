using AgentKeel.Core.Mcp;

namespace AgentKeel.Core.Catalog;

/// <summary>A server in the shared catalog: its definition, its scope and which agents get it.</summary>
public sealed record CatalogServer
{
    public const string GlobalScope = "common";

    public required McpServer Server { get; init; }

    /// <summary>Folder under <c>mcp/</c>; <see cref="GlobalScope"/> means every workspace on every machine.</summary>
    public string Scope { get; init; } = GlobalScope;

    /// <summary>When non-empty, only these agents get the server.</summary>
    public IReadOnlyList<string> Include { get; init; } = [];

    /// <summary>Agents that never get the server.</summary>
    public IReadOnlyList<string> Exclude { get; init; } = [];

    /// <summary>Free text shown in the app.</summary>
    public string? Description { get; init; }

    public string Name => Server.Name;

    /// <summary>
    /// The scope is marked global in <c>keel.toml</c>: its folder sorts servers by client or tenant, but they
    /// still go to every agent like <c>common</c>. Set when the catalog is loaded, never stored per server.
    /// </summary>
    public bool ScopeIsGlobal { get; init; }

    public bool IsGlobal => Scope == GlobalScope || ScopeIsGlobal;

    public bool AppliesTo(string agentId) =>
        !Exclude.Contains(agentId) && (Include.Count == 0 || Include.Contains(agentId));
}
