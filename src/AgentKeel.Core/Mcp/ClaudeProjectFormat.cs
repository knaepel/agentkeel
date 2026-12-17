using System.Text.Json.Nodes;

namespace AgentKeel.Core.Mcp;

/// <summary>
/// Claude Code's local scope: <c>projects["&lt;path&gt;"].mcpServers</c> inside <c>~/.claude.json</c>.
/// Servers reach one project without adding any file to its repository.
/// </summary>
public sealed class ClaudeProjectFormat(string projectPath) : IMcpConfigFormat
{
    private readonly McpServersJsonFormat _inner = new(new AgentCapabilities { PreRegisteredOAuthClient = true });

    public AgentCapabilities Capabilities => _inner.Capabilities;

    public IReadOnlyList<McpServer> Read(string content)
    {
        var root = Json.ParseObject(content);
        return root["projects"]?[projectPath] is JsonObject project
            ? _inner.Read(project.ToJsonString())
            : [];
    }

    public string Write(string? content, IReadOnlyCollection<McpServer> upsert, IReadOnlyCollection<string> remove)
    {
        var root = Json.ParseForWrite(content);
        var projects = Json.Section(root, "projects");
        var project = projects[projectPath] as JsonObject ?? [];
        var updated = Json.ParseObject(_inner.Write(project.ToJsonString(), upsert, remove));
        projects[projectPath] = updated;
        return Json.Serialize(root);
    }
}
