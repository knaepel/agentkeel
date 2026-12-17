using System.Text.RegularExpressions;

namespace AgentKeel.Core.Mcp;

/// <summary>Where one client's <c>mcpServers</c>-style file differs from Claude Code's.</summary>
public sealed partial record JsonDialect
{
    public static JsonDialect Default { get; } = new();

    /// <summary>Clients that write environment references as <c>${env:NAME}</c> (VS Code, Cursor, Windsurf, Roo Code).</summary>
    public static JsonDialect EnvColon { get; } = new()
    {
        ToAgent = ToEnvColon,
        FromAgent = FromEnvColon,
    };

    /// <summary>The <c>type</c> value written for streamable HTTP (Cline <c>streamableHttp</c>, Roo Code <c>streamable-http</c>).</summary>
    public string HttpType { get; init; } = "http";

    /// <summary>Remote entries always carry <c>type</c>, even when stdio entries do not.</summary>
    public bool RemoteType { get; init; }

    /// <summary>What an entry with a URL but no <c>type</c> means (Cline treats it as SSE).</summary>
    public McpTransport UrlWithoutType { get; init; } = McpTransport.Http;

    /// <summary>The client switches servers off with <c>disabled: true</c> instead of <c>enabled: false</c>.</summary>
    public bool DisabledKey { get; init; }

    /// <summary>Translates a value from the common <c>${NAME}</c> syntax into the client's.</summary>
    public Func<string, string>? ToAgent { get; init; }

    /// <summary>Translates a value from the client's variable syntax into <c>${NAME}</c>.</summary>
    public Func<string, string>? FromAgent { get; init; }

    internal static string ToEnvColon(string value) => StandardReference().Replace(value, "${env:$1}");

    internal static string FromEnvColon(string value) => EnvColonReference().Replace(value, "${$1}");

    [GeneratedRegex(@"\$\{env:([A-Za-z_][A-Za-z0-9_]*)\}")]
    private static partial Regex EnvColonReference();

    [GeneratedRegex(@"\$\{([A-Za-z_][A-Za-z0-9_]*)\}")]
    private static partial Regex StandardReference();
}
