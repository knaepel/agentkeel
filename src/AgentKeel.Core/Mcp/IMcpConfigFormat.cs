namespace AgentKeel.Core.Mcp;

/// <summary>What an agent's MCP configuration can express.</summary>
public sealed record AgentCapabilities
{
    public bool Remote { get; init; } = true;

    public bool Sse { get; init; } = true;

    /// <summary>The agent keeps a disabled entry; otherwise disabled servers are left out.</summary>
    public bool EnabledFlag { get; init; }

    /// <summary>The agent expands <c>${VAR}</c> (in its own syntax) in env, args, URL and headers.</summary>
    public bool VariableReferences { get; init; } = true;

    /// <summary>The agent's file can name a pre-registered OAuth client and its callback port.</summary>
    public bool PreRegisteredOAuthClient { get; init; }

    public bool Supports(McpServer server) => server.Transport switch
    {
        McpTransport.Stdio => true,
        McpTransport.Http => Remote,
        McpTransport.Sse => Remote && Sse,
        _ => false,
    };
}

/// <summary>Reads and rewrites the user-level MCP servers in one agent's configuration file.</summary>
public interface IMcpConfigFormat
{
    AgentCapabilities Capabilities { get; }

    /// <exception cref="McpConfigException">The content is not valid for this format.</exception>
    IReadOnlyList<McpServer> Read(string content);

    /// <summary>
    /// Returns the new file content: every server in <paramref name="upsert"/> written, every name in
    /// <paramref name="remove"/> deleted, everything else in the file left as it was.
    /// </summary>
    /// <param name="content">Current content, or null when the file does not exist yet.</param>
    /// <exception cref="McpConfigException">The file cannot be rewritten safely (e.g. it holds comments).</exception>
    string Write(string? content, IReadOnlyCollection<McpServer> upsert, IReadOnlyCollection<string> remove);
}

public sealed class McpConfigException(string message, Exception? inner = null) : Exception(message, inner);
