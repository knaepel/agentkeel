using AgentKeel.Core.Environment;
using AgentKeel.Core.Mcp;

namespace AgentKeel.Core.Agents;

/// <summary>An agent AgentKeel knows, where it keeps its user-level MCP configuration and how that file is shaped.</summary>
/// <param name="Id">Stable identifier used in the catalog, e.g. <c>claude-code</c>.</param>
/// <param name="DisplayName">Name shown to people.</param>
/// <param name="McpConfigCandidates">Candidate files in order of preference; the first existing one wins.</param>
/// <param name="Format">Reads and writes the file's MCP section.</param>
/// <param name="Core">Core agents are always shown; other clients only when their file exists.</param>
/// <param name="InstallMarkers">
/// Paths whose existence proves the agent is installed when it has no MCP file yet. Agents that create
/// their MCP file only on demand (OpenCode 2) would otherwise look missing on a freshly installed machine.
/// </param>
public sealed record AgentDefinition(
    string Id,
    string DisplayName,
    Func<HostEnvironment, IReadOnlyList<string>> McpConfigCandidates,
    IMcpConfigFormat Format,
    bool Core = true,
    Func<HostEnvironment, IReadOnlyList<string>>? InstallMarkers = null)
{
    /// <summary>Compact column label for tables.</summary>
    public string ShortName => Id switch
    {
        "claude-code" => "Claude Code",
        "claude-desktop" => "Claude Desktop",
        "codex" => "Codex",
        "opencode" => "OpenCode",
        "gemini-cli" => "Gemini",
        "vscode" => "VS Code",
        "lm-studio" => "LM Studio",
        "roo-code" => "Roo",
        _ => DisplayName,
    };
}
