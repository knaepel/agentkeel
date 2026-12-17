using AgentKeel.Core.Environment;
using AgentKeel.Core.Mcp;

namespace AgentKeel.Core.Agents;

/// <summary>Where an agent's MCP configuration lives on this machine, and whether it is there yet.</summary>
public sealed record DetectedAgent(AgentDefinition Agent, string ConfigPath, bool ConfigExists)
{
    /// <summary>
    /// The agent is present on this machine, even when it has no MCP file yet. A file that exists always
    /// counts; agents that create theirs only on demand also report their install markers.
    /// </summary>
    public bool Installed { get; init; } = ConfigExists;
}

/// <summary>A detected agent with the MCP servers read from its file, or the error that stopped reading.</summary>
public sealed record AgentSnapshot(DetectedAgent Detected, string? Content, IReadOnlyList<McpServer> Servers, string? Error)
{
    public AgentDefinition Agent => Detected.Agent;
}

public static class AgentDetector
{
    /// <summary>
    /// Resolves every agent's configuration file. An agent without an existing file
    /// reports its preferred path, which is where AgentKeel would create it.
    /// Non-core clients are only returned when their file exists.
    /// </summary>
    public static IReadOnlyList<DetectedAgent> Detect(
        HostEnvironment env,
        IEnumerable<AgentDefinition> agents,
        Func<string, bool> pathExists)
    {
        return agents
            .Select(agent =>
            {
                var candidates = agent.McpConfigCandidates(env);
                var existing = candidates.FirstOrDefault(pathExists);
                var installed = existing is not null
                    || (agent.InstallMarkers?.Invoke(env) ?? []).Any(pathExists);
                return new DetectedAgent(agent, existing ?? candidates[0], existing is not null)
                {
                    Installed = installed,
                };
            })
            .Where(d => d.Agent.Core || d.ConfigExists)
            .ToList();
    }

    public static IReadOnlyList<DetectedAgent> DetectCurrent() =>
        Detect(HostEnvironment.Current(), KnownAgents.All, Path.Exists);

    public static AgentSnapshot Read(DetectedAgent detected, Func<string, string> readFile)
    {
        if (!detected.ConfigExists)
        {
            return new AgentSnapshot(detected, null, [], null);
        }

        try
        {
            var content = readFile(detected.ConfigPath);
            return new AgentSnapshot(detected, content, detected.Agent.Format.Read(content), null);
        }
        catch (Exception e) when (e is McpConfigException or IOException or UnauthorizedAccessException)
        {
            return new AgentSnapshot(detected, null, [], e.Message);
        }
    }

    public static IReadOnlyList<AgentSnapshot> ScanCurrent() =>
        DetectCurrent().Select(d => Read(d, File.ReadAllText)).ToList();
}
