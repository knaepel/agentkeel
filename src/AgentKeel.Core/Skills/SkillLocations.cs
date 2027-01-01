using AgentKeel.Core.Environment;

namespace AgentKeel.Core.Skills;

/// <summary>A user-level folder from which an agent loads skills.</summary>
/// <param name="Id">Stable key, also used as matrix column.</param>
/// <param name="LinkTarget">True for folders that get one link per common skill; the others only lose duplicate copies.</param>
/// <param name="AgentId">The agent the folder belongs to, or null for the folder several agents share.</param>
public sealed record SkillDirectory(string Id, string DisplayName, string Path, bool LinkTarget, string? AgentId);

/// <param name="RelativePath">Relative to the project and slash-separated.</param>
/// <param name="AgentId">The agent the folder belongs to, or null for the folder several agents share.</param>
public sealed record ProjectSkillDirectory(string RelativePath, string? AgentId);

public sealed record InstructionFile(string AgentId, string Path);

/// <summary>
/// Where agents look for skills and instructions on a machine, per platform. See docs/agents.md.
/// </summary>
public static class SkillLocations
{
    /// <summary>Project-level skill folders inside a workspace root or repository.</summary>
    public static IReadOnlyList<ProjectSkillDirectory> ProjectDirectories { get; } =
        [new(".claude/skills", "claude-code"), new(".agents/skills", null), new(".vibe/skills", "vibe")];

    /// <summary>Agent worktrees live inside the repository and must not show up as untracked files.</summary>
    public const string WorktreesExclude = "/.claude/worktrees/";

    public static string ClaudeHome(HostEnvironment env) =>
        env.Variable("CLAUDE_CONFIG_DIR") ?? env.Combine(env.Home, ".claude");

    public static string CodexHome(HostEnvironment env) =>
        env.Variable("CODEX_HOME") ?? env.Combine(env.Home, ".codex");

    public static string PiHome(HostEnvironment env) =>
        env.Variable("PI_CODING_AGENT_DIR") ?? env.Combine(env.Home, ".pi", "agent");

    public static string VibeHome(HostEnvironment env) =>
        env.Variable("VIBE_HOME") ?? env.Combine(env.Home, ".vibe");

    /// <summary>Grok shares its home override across configuration, skills and instructions.</summary>
    public static string GrokHome(HostEnvironment env) =>
        env.Variable("GROK_HOME") ?? env.Combine(env.Home, ".grok");

    /// <summary>Grok reads shared skills from .agents, so its native folder needs no extra links.</summary>
    public static IReadOnlyList<SkillDirectory> GlobalDirectories(HostEnvironment env) =>
    [
        new("claude", "Claude", env.Combine(ClaudeHome(env), "skills"), LinkTarget: true, "claude-code"),
        new("agents", "Agents", env.Combine(env.Home, ".agents", "skills"), LinkTarget: true, AgentId: null),
        new("opencode", "OpenCode", env.Combine(env.XdgConfig, "opencode", "skills"), LinkTarget: false, "opencode"),
        new("pi", "pi", env.Combine(PiHome(env), "skills"), LinkTarget: false, "pi"),
        new("codex", "Codex", env.Combine(CodexHome(env), "skills"), LinkTarget: false, "codex"),
        new("grok", "Grok CLI", env.Combine(GrokHome(env), "skills"), LinkTarget: false, "grok"),
        new("vibe", "Vibe", env.Combine(VibeHome(env), "skills"), LinkTarget: true, "vibe"),
    ];

    /// <summary>Global instruction files that receive the managed block.</summary>
    public static IReadOnlyList<InstructionFile> InstructionFiles(HostEnvironment env) =>
    [
        new("claude-code", env.Combine(ClaudeHome(env), "CLAUDE.md")),
        new("codex", env.Combine(CodexHome(env), "AGENTS.md")),
        new("pi", env.Combine(PiHome(env), "AGENTS.md")),
        new("vibe", env.Combine(VibeHome(env), "AGENTS.md")),
        new("grok", env.Combine(GrokHome(env), "AGENTS.md")),
    ];

    public static string StateFile(KeelPaths paths, HostEnvironment env) => env.Combine(paths.StateDirectory, "skill-links.json");
}
