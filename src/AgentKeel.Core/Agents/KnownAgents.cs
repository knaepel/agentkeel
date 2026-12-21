using AgentKeel.Core.Environment;
using AgentKeel.Core.Mcp;
using AgentKeel.Core.Skills;

namespace AgentKeel.Core.Agents;

/// <summary>
/// The agents AgentKeel reads and writes. Paths follow each agent's documentation;
/// see docs/agents.md for sources and what has been verified on which platform.
/// </summary>
public static class KnownAgents
{
    public static readonly AgentDefinition ClaudeCode = new(
        "claude-code",
        "Claude Code",
        env => [env.Combine(env.Variable("CLAUDE_CONFIG_DIR") ?? env.Home, ".claude.json")],
        new McpServersJsonFormat(new AgentCapabilities { PreRegisteredOAuthClient = true }));

    public static readonly AgentDefinition ClaudeDesktop = new(
        "claude-desktop",
        "Claude Desktop",
        env => env.Platform == HostPlatform.Windows
            ? [
                env.Combine(env.AppData, "Claude", "claude_desktop_config.json"),
                // MSIX installs redirect %APPDATA% into the package's private folder.
                env.Combine(env.Variable("LOCALAPPDATA") ?? env.Combine(env.Home, "AppData", "Local"),
                    "Packages", "Claude_pzs8sxrjxfjjc", "LocalCache", "Roaming", "Claude", "claude_desktop_config.json"),
            ]
            : [env.Combine(env.AppData, "Claude", "claude_desktop_config.json")],
        new McpServersJsonFormat(new AgentCapabilities { Remote = false, VariableReferences = false }, WriteType: false));

    /// <summary>Codex CLI, the Codex IDE extension and the ChatGPT desktop app share this file.</summary>
    public static readonly AgentDefinition Codex = new(
        "codex",
        "Codex / ChatGPT",
        env => [env.Combine(env.Variable("CODEX_HOME") ?? env.Combine(env.Home, ".codex"), "config.toml")],
        new CodexFormat());

    public static readonly AgentDefinition OpenCode = new(
        "opencode",
        "OpenCode",
        env => [
            env.Combine(env.XdgConfig, "opencode", "opencode.json"),
            env.Combine(env.XdgConfig, "opencode", "opencode.jsonc"),
        ],
        new OpenCodeFormat(),
        InstallMarkers: env => [env.Combine(env.XdgConfig, "opencode")]);

    public static readonly AgentDefinition Pi = new(
        "pi",
        "pi",
        env => [env.Combine(env.Variable("PI_CODING_AGENT_DIR") ?? env.Combine(env.Home, ".pi", "agent"), "mcp.json")],
        new McpServersJsonFormat(new AgentCapabilities { Sse = false, EnabledFlag = true }, WriteType: false));

    /// <summary>Mistral Vibe CLI: <c>[[mcp_servers]]</c> in <c>~/.vibe/config.toml</c>; <c>VIBE_HOME</c> overrides the folder.</summary>
    public static readonly AgentDefinition Vibe = new(
        "vibe",
        "Vibe",
        env => [env.Combine(env.Variable("VIBE_HOME") ?? env.Combine(env.Home, ".vibe"), "config.toml")],
        new VibeFormat());

    public static readonly AgentDefinition Grok = new(
        "grok",
        "Grok CLI",
        env => [env.Combine(SkillLocations.GrokHome(env), "config.toml")],
        new GrokFormat(),
        InstallMarkers: env => [SkillLocations.GrokHome(env)]);

    public static IReadOnlyList<AgentDefinition> Core { get; } = [ClaudeCode, ClaudeDesktop, Codex, OpenCode, Pi, Vibe, Grok];

    /// <summary>Core agents plus further clients (shown only when installed).</summary>
    public static IReadOnlyList<AgentDefinition> All { get; } = [.. Core, .. OtherClients.All];
}
