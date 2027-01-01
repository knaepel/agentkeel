using AgentKeel.Core.Agents;
using AgentKeel.Core.Environment;
using AgentKeel.Core.Sync;
using AgentKeel.Core.Skills;

namespace AgentKeel.Core.Tests;

public class KnownAgentsTests
{
    public static TheoryData<string, HostEnvironment, string> PreferredPaths => new()
    {
        { "claude-code", TestData.Linux(), "/home/alex/.claude.json" },
        { "claude-code", TestData.Windows(), @"C:\Users\alex\.claude.json" },
        { "claude-code", TestData.Linux(("CLAUDE_CONFIG_DIR", "/opt/claude")), "/opt/claude/.claude.json" },
        { "claude-desktop", TestData.Linux(), "/home/alex/.config/Claude/claude_desktop_config.json" },
        { "claude-desktop", TestData.Mac(), "/Users/alex/Library/Application Support/Claude/claude_desktop_config.json" },
        { "claude-desktop", TestData.Windows(("APPDATA", @"D:\Roaming")), @"D:\Roaming\Claude\claude_desktop_config.json" },
        { "claude-desktop", TestData.Windows(), @"C:\Users\alex\AppData\Roaming\Claude\claude_desktop_config.json" },
        { "codex", TestData.Mac(), "/Users/alex/.codex/config.toml" },
        { "codex", TestData.Windows(("CODEX_HOME", @"E:\codex")), @"E:\codex\config.toml" },
        { "opencode", TestData.Linux(("XDG_CONFIG_HOME", "/xdg")), "/xdg/opencode/opencode.json" },
        { "opencode", TestData.Windows(), @"C:\Users\alex\.config\opencode\opencode.json" },
        { "pi", TestData.Linux(), "/home/alex/.pi/agent/mcp.json" },
        { "pi", TestData.Windows(), @"C:\Users\alex\.pi\agent\mcp.json" },
        { "vibe", TestData.Linux(), "/home/alex/.vibe/config.toml" },
        { "vibe", TestData.Mac(), "/Users/alex/.vibe/config.toml" },
        { "vibe", TestData.Windows(), @"C:\Users\alex\.vibe\config.toml" },
        { "vibe", TestData.Linux(("VIBE_HOME", "/opt/vibe")), "/opt/vibe/config.toml" },
        { "grok", TestData.Linux(), "/home/alex/.grok/config.toml" },
        { "grok", TestData.Mac(), "/Users/alex/.grok/config.toml" },
        { "grok", TestData.Windows(), @"C:\Users\alex\.grok\config.toml" },
        { "grok", TestData.Linux(("GROK_HOME", "/opt/grok")), "/opt/grok/config.toml" },
    };

    public static TheoryData<HostEnvironment, string, string> GrokPaths => new()
    {
        { TestData.Linux(("GROK_HOME", "/opt/grok")), "/opt/grok/AGENTS.md", "/home/alex/.grok/config.toml" },
        { TestData.Mac(), "/Users/alex/.grok/AGENTS.md", "/Users/alex/.grok/config.toml" },
        { TestData.Windows(), @"C:\Users\alex\.grok\AGENTS.md", @"C:\Users\alex\.grok\config.toml" },
    };

    [Theory]
    [MemberData(nameof(GrokPaths))]
    public void Grok_UsesHomeOverrideOnlyForGlobalFiles(HostEnvironment env, string instructions, string projectConfig)
    {
        var target = ProjectTargets.For(env, KnownAgents.Grok, env.Home, KnownAgents.Grok.McpConfigCandidates(env).Single());

        Assert.Contains(instructions, SkillLocations.InstructionFiles(env).Select(f => f.Path));
        Assert.NotNull(target);
        Assert.Equal(projectConfig, target.ConfigPath);
        Assert.Equal(".grok/config.toml", target.RepoRelativeFile);
    }

    [Theory]
    [MemberData(nameof(PreferredPaths))]
    public void PreferredPath_FollowsPlatformRules(string agentId, HostEnvironment env, string expected)
    {
        var agent = KnownAgents.All.Single(a => a.Id == agentId);

        var actual = agent.McpConfigCandidates(env)[0];

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void ClaudeDesktop_OnWindows_AlsoChecksMsixFolder()
    {
        var candidates = KnownAgents.ClaudeDesktop.McpConfigCandidates(TestData.Windows());

        Assert.Contains(
            @"C:\Users\alex\AppData\Local\Packages\Claude_pzs8sxrjxfjjc\LocalCache\Roaming\Claude\claude_desktop_config.json",
            candidates);
    }

    [Fact]
    public void Ids_AreUnique()
    {
        var ids = KnownAgents.All.Select(a => a.Id).ToList();

        Assert.Equal(ids.Count, ids.Distinct().Count());
    }
}
