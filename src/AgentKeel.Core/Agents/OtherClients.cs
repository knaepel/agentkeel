using AgentKeel.Core.Environment;
using AgentKeel.Core.Mcp;

namespace AgentKeel.Core.Agents;

/// <summary>
/// Further MCP clients beyond the core agents. They appear only when their file exists.
/// Paths and formats follow each client's documentation; see docs/agents.md for sources and verification.
/// </summary>
public static class OtherClients
{
    public static readonly AgentDefinition Cursor = new(
        "cursor",
        "Cursor",
        env => [env.Combine(env.Home, ".cursor", "mcp.json")],
        new McpServersJsonFormat(new AgentCapabilities(), WriteType: false, Dialect: JsonDialect.EnvColon),
        Core: false);

    /// <summary>VS Code (GitHub Copilot) user profile <c>mcp.json</c>; <c>inputs</c> stay untouched.</summary>
    public static readonly AgentDefinition VsCode = new(
        "vscode",
        "VS Code",
        env => [env.Combine(VsCodeUserDirectory(env), "mcp.json")],
        new McpServersJsonFormat(new AgentCapabilities(), RootKey: "servers", Dialect: JsonDialect.EnvColon),
        Core: false);

    public static readonly AgentDefinition GeminiCli = new(
        "gemini-cli",
        "Gemini CLI",
        env => [env.Combine(env.Home, ".gemini", "settings.json")],
        new GeminiFormat(),
        Core: false);

    public static readonly AgentDefinition Junie = new(
        "junie",
        "JetBrains Junie",
        env => [env.Combine(env.Home, ".junie", "mcp", "mcp.json")],
        new McpServersJsonFormat(new AgentCapabilities { VariableReferences = false }, WriteType: false),
        Core: false);

    public static readonly AgentDefinition Windsurf = new(
        "windsurf",
        "Windsurf",
        env => [env.Combine(env.Home, ".codeium", "windsurf", "mcp_config.json")],
        new McpServersJsonFormat(
            new AgentCapabilities { EnabledFlag = true },
            WriteType: false,
            UrlKey: "serverUrl",
            Dialect: JsonDialect.EnvColon with { DisabledKey = true }),
        Core: false);

    public static readonly AgentDefinition Kiro = new(
        "kiro",
        "Kiro",
        env => [env.Combine(env.Home, ".kiro", "settings", "mcp.json")],
        new McpServersJsonFormat(
            new AgentCapabilities { EnabledFlag = true },
            WriteType: false,
            Dialect: new JsonDialect { DisabledKey = true }),
        Core: false);

    public static readonly AgentDefinition LmStudio = new(
        "lm-studio",
        "LM Studio",
        env => [env.Combine(env.Home, ".lmstudio", "mcp.json")],
        new McpServersJsonFormat(new AgentCapabilities { VariableReferences = false }, WriteType: false),
        Core: false);

    public static readonly AgentDefinition Zed = new(
        "zed",
        "Zed",
        env => [env.Platform == HostPlatform.Windows
            ? env.Combine(env.AppData, "Zed", "settings.json")
            : env.Combine(env.XdgConfig, "zed", "settings.json")],
        new ZedFormat(),
        Core: false);

    /// <summary>Cline in VS Code, then the Cline CLI. A URL without <c>type</c> means SSE to Cline.</summary>
    public static readonly AgentDefinition Cline = new(
        "cline",
        "Cline",
        env => [
            env.Combine(VsCodeUserDirectory(env), "globalStorage", "saoudrizwan.claude-dev", "settings", "cline_mcp_settings.json"),
            env.Combine(env.Home, ".cline", "data", "settings", "cline_mcp_settings.json"),
        ],
        new McpServersJsonFormat(
            new AgentCapabilities { EnabledFlag = true, VariableReferences = false },
            WriteType: false,
            Dialect: new JsonDialect
            {
                HttpType = "streamableHttp",
                RemoteType = true,
                UrlWithoutType = McpTransport.Sse,
                DisabledKey = true,
            }),
        Core: false);

    /// <summary>Roo Code in VS Code. Remote entries must carry <c>type</c>.</summary>
    public static readonly AgentDefinition RooCode = new(
        "roo-code",
        "Roo Code",
        env => [env.Combine(VsCodeUserDirectory(env), "globalStorage", "rooveterinaryinc.roo-cline", "settings", "mcp_settings.json")],
        new McpServersJsonFormat(
            new AgentCapabilities { EnabledFlag = true },
            WriteType: false,
            Dialect: JsonDialect.EnvColon with { HttpType = "streamable-http", RemoteType = true, DisabledKey = true }),
        Core: false);

    /// <summary>Amp keeps its servers under the literal key <c>amp.mcpServers</c>.</summary>
    public static readonly AgentDefinition Amp = new(
        "amp",
        "Amp",
        env => [env.Combine(env.Home, ".config", "amp", "settings.json")],
        new McpServersJsonFormat(new AgentCapabilities(), RootKey: "amp.mcpServers", WriteType: false),
        Core: false);

    public static IReadOnlyList<AgentDefinition> All { get; } =
        [Cursor, VsCode, GeminiCli, Junie, Windsurf, Kiro, LmStudio, Zed, Cline, RooCode, Amp];

    /// <summary>VS Code's per-user settings folder: <c>Code/User</c> under the platform's app-data directory.</summary>
    internal static string VsCodeUserDirectory(HostEnvironment env) => env.Combine(env.AppData, "Code", "User");
}
