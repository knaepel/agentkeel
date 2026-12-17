namespace AgentKeel.Core.Doctor;

public enum DoctorStatus
{
    /// <summary>The server answered <c>initialize</c> and listed its tools.</summary>
    Ok,

    /// <summary>The server failed to start, broke the protocol or answered with an error.</summary>
    Error,

    /// <summary>No answer within the timeout.</summary>
    Timeout,

    /// <summary>The server rejected the request as unauthenticated (HTTP 401/403); the agent usually handles OAuth.</summary>
    NeedsAuth,

    /// <summary>Values reference the vault and no resolver was supplied.</summary>
    NeedsVault,

    /// <summary>AgentKeel cannot check this kind of server (e.g. the legacy SSE transport).</summary>
    Unsupported,
}

/// <summary>What one health check found out about one MCP server.</summary>
/// <param name="ToolTokens">Approximate tokens the tool list costs in every prompt: its JSON length / 4.</param>
public sealed record DoctorResult(
    string Name,
    DoctorStatus Status,
    TimeSpan Duration,
    string? Error = null,
    string? ServerName = null,
    string? ServerVersion = null,
    string? ProtocolVersion = null,
    int ToolCount = 0,
    int ToolTokens = 0,
    bool Prompts = false,
    bool Resources = false)
{
    public bool Ok => Status == DoctorStatus.Ok;
}
