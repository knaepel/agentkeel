namespace AgentKeel.Core.Mcp;

public enum McpTransport
{
    Stdio,
    Http,
    Sse,
}

/// <summary>
/// One MCP server as an agent has it configured, translated into a common shape.
/// Variable references are normalised to <c>${NAME}</c> so the same server written in
/// two dialects compares equal.
/// </summary>
public sealed record McpServer
{
    public required string Name { get; init; }

    public McpTransport Transport { get; init; } = McpTransport.Stdio;

    public string? Command { get; init; }

    public IReadOnlyList<string> Args { get; init; } = [];

    public IReadOnlyDictionary<string, string> Env { get; init; } = new Dictionary<string, string>();

    public string? Url { get; init; }

    public IReadOnlyDictionary<string, string> Headers { get; init; } = new Dictionary<string, string>();

    /// <summary>False when the agent keeps the entry but has switched it off.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>True when the agent manages OAuth for this server itself.</summary>
    public bool UsesOAuth { get; init; }

    /// <summary>
    /// The pre-registered client to sign in with. Null leaves the choice to the agent: AgentKeel then
    /// keeps whatever OAuth settings the agent's entry already has.
    /// </summary>
    public OAuthClient? OAuthClient { get; init; }

    /// <summary>True when this agent entry already defines everything <paramref name="wanted"/> asks for.</summary>
    public bool Satisfies(McpServer wanted) =>
        (wanted.OAuthClient is null ? this with { OAuthClient = null } : this).DefinitionKey() == wanted.DefinitionKey();

    /// <summary>
    /// True when this agent entry is still what AgentKeel last wrote. An OAuth client added in the agent
    /// counts as unchanged unless <paramref name="wanted"/> would replace it with another one.
    /// </summary>
    public bool IsUnchangedSince(string written, McpServer? wanted = null)
    {
        if (DefinitionKey() == written)
        {
            return true;
        }

        var replacesClient = OAuthClient is not null && wanted?.OAuthClient is { } other && other != OAuthClient;
        return !replacesClient && (this with { OAuthClient = null }).DefinitionKey() == written;
    }

    /// <summary>
    /// A stable key for "same definition": transport, command line, environment, URL, headers and OAuth client.
    /// <see cref="Enabled"/> is deliberately left out; it is shown separately.
    /// So is <see cref="UsesOAuth"/>: no format writes it, so an agent file that was just written
    /// may not report it back.
    /// </summary>
    public string DefinitionKey()
    {
        static string Map(IReadOnlyDictionary<string, string> map) =>
            string.Join('\u001f', map.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}={p.Value}"));

        return string.Join('\u001e',
            Transport.ToString(),
            Command ?? string.Empty,
            string.Join('\u001f', Args),
            Map(Env),
            Url ?? string.Empty,
            Map(Headers),
            // Empty without a client: keeps keys comparable with those already stored in the sync state.
            OAuthClient is null ? string.Empty : $"{OAuthClient.ClientId}\u001f{OAuthClient.CallbackPort}");
    }
}
