using AgentKeel.Core.Agents;
using AgentKeel.Core.Environment;
using AgentKeel.Core.Mcp;
using AgentKeel.Core.Skills;

namespace AgentKeel.Core.Sync;

/// <summary>A project-level MCP file for one agent in one project folder.</summary>
/// <param name="Target">State key <c>agent-id@project-path</c>.</param>
/// <param name="RepoRelativeFile">File created inside the project, to be kept out of git; null when the file lives outside.</param>
public sealed record ProjectTarget(string Target, AgentDefinition Agent, string ProjectPath, string ConfigPath, string? RepoRelativeFile);

/// <summary>
/// Where each agent reads project-level MCP servers. Scoped catalog servers are written there for every
/// project (workspace root and git repositories below it) of the scope's workspace.
/// </summary>
public static class ProjectTargets
{
    /// <summary>The project file for an agent, or null when the agent has no project-level MCP file.</summary>
    /// <param name="userConfigPath">The agent's user-level config path (Claude Code keeps project servers in it).</param>
    public static ProjectTarget? For(HostEnvironment env, AgentDefinition agent, string projectPath, string userConfigPath)
    {
        string Target() => $"{agent.Id}@{projectPath}";
        return agent.Id switch
        {
            "claude-code" => new ProjectTarget(Target(),
                agent with { Format = new ClaudeProjectFormat(projectPath) }, projectPath, userConfigPath, null),
            "codex" => new ProjectTarget(Target(), agent, projectPath, env.Combine(projectPath, ".codex", "config.toml"), ".codex/config.toml"),
            "pi" => new ProjectTarget(Target(), agent, projectPath, env.Combine(projectPath, ".pi", "mcp.json"), ".pi/mcp.json"),
            "opencode" => new ProjectTarget(Target(), agent, projectPath, env.Combine(projectPath, "opencode.json"), "opencode.json"),
            "grok" => new ProjectTarget(Target(), agent, projectPath, env.Combine(projectPath, ".grok", "config.toml"), ".grok/config.toml"),
            "vibe" => new ProjectTarget(Target(), agent, projectPath, env.Combine(projectPath, ".vibe", "config.toml"), ".vibe/config.toml"),
            _ => null,
        };
    }

    /// <summary>The workspace root plus every git repository or worktree below it (not inside repositories).</summary>
    public static IReadOnlyList<string> Projects(string workspace) =>
        Directory.Exists(workspace)
            ? new[] { Path.GetFullPath(workspace) }.Concat(GitRepositories.Find(workspace)).Distinct(StringComparer.Ordinal).ToList()
            : [];

    /// <summary>Adds <c>/relative/file</c> to the repository's <c>info/exclude</c> so created files stay out of git.</summary>
    public static void Exclude(string projectPath, string repoRelativeFile)
    {
        var gitDir = GitDirectory(projectPath);
        if (gitDir is null)
        {
            return;
        }
        var exclude = Path.Combine(gitDir, "info", "exclude");
        var line = "/" + repoRelativeFile.TrimStart('/');
        var existing = File.Exists(exclude) ? File.ReadAllLines(exclude) : [];
        if (existing.Contains(line))
        {
            return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(exclude)!);
        File.AppendAllText(exclude, (existing.Length > 0 && !File.ReadAllText(exclude).EndsWith('\n') ? "\n" : string.Empty) + line + "\n");
    }

    /// <summary>The git directory holding <c>info/exclude</c>; for worktrees the shared common directory.</summary>
    public static string? GitDirectory(string projectPath)
    {
        var dotGit = Path.Combine(projectPath, ".git");
        if (Directory.Exists(dotGit))
        {
            return dotGit;
        }
        if (!File.Exists(dotGit))
        {
            return null;
        }
        var pointer = File.ReadAllText(dotGit).Trim();
        if (!pointer.StartsWith("gitdir:", StringComparison.Ordinal))
        {
            return null;
        }
        var gitDir = Path.GetFullPath(Path.Combine(projectPath, pointer["gitdir:".Length..].Trim()));
        var commonFile = Path.Combine(gitDir, "commondir");
        return File.Exists(commonFile)
            ? Path.GetFullPath(Path.Combine(gitDir, File.ReadAllText(commonFile).Trim()))
            : gitDir;
    }
}
