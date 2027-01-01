using AgentKeel.Core.Agents;
using AgentKeel.Core.Environment;
using AgentKeel.Core.Skills;

namespace AgentKeel.Core.Tests.Skills;

public class SkillLocationsTests
{
    public static TheoryData<HostEnvironment, string[]> GlobalDirectories => new()
    {
        {
            TestData.Linux(),
            ["/home/alex/.claude/skills", "/home/alex/.agents/skills", "/home/alex/.config/opencode/skills", "/home/alex/.pi/agent/skills", "/home/alex/.codex/skills", "/home/alex/.grok/skills", "/home/alex/.vibe/skills"]
        },
        {
            TestData.Mac(),
            ["/Users/alex/.claude/skills", "/Users/alex/.agents/skills", "/Users/alex/.config/opencode/skills", "/Users/alex/.pi/agent/skills", "/Users/alex/.codex/skills", "/Users/alex/.grok/skills", "/Users/alex/.vibe/skills"]
        },
        {
            TestData.Windows(),
            [@"C:\Users\alex\.claude\skills", @"C:\Users\alex\.agents\skills", @"C:\Users\alex\.config\opencode\skills", @"C:\Users\alex\.pi\agent\skills", @"C:\Users\alex\.codex\skills", @"C:\Users\alex\.grok\skills", @"C:\Users\alex\.vibe\skills"]
        },
        {
            TestData.Linux(("CLAUDE_CONFIG_DIR", "/opt/claude"), ("XDG_CONFIG_HOME", "/xdg"), ("PI_CODING_AGENT_DIR", "/opt/pi"), ("CODEX_HOME", "/opt/codex"), ("VIBE_HOME", "/opt/vibe"), ("GROK_HOME", "/opt/grok")),
            ["/opt/claude/skills", "/home/alex/.agents/skills", "/xdg/opencode/skills", "/opt/pi/skills", "/opt/codex/skills", "/opt/grok/skills", "/opt/vibe/skills"]
        },
    };

    [Theory]
    [MemberData(nameof(GlobalDirectories))]
    public void GlobalDirectories_FollowPlatformRules(HostEnvironment env, string[] expected)
    {
        var actual = SkillLocations.GlobalDirectories(env).Select(d => d.Path);

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void GlobalDirectories_OnlyClaudeAgentsAndVibeGetLinks()
    {
        var linked = SkillLocations.GlobalDirectories(TestData.Linux()).Where(d => d.LinkTarget).Select(d => d.Id);

        Assert.Equal(["claude", "agents", "vibe"], linked);
    }

    [Fact]
    public void InstructionFiles_OnWindows_UseAgentHomes()
    {
        var files = SkillLocations.InstructionFiles(TestData.Windows(("CODEX_HOME", @"E:\codex")));

        Assert.Equal([@"C:\Users\alex\.claude\CLAUDE.md", @"E:\codex\AGENTS.md", @"C:\Users\alex\.pi\agent\AGENTS.md", @"C:\Users\alex\.vibe\AGENTS.md", @"C:\Users\alex\.grok\AGENTS.md"], files.Select(f => f.Path));
    }

    [Fact]
    public void AgentIds_NameKnownAgents()
    {
        var env = TestData.Linux();
        var ids = SkillLocations.GlobalDirectories(env).Select(d => d.AgentId)
            .Concat(SkillLocations.ProjectDirectories.Select(d => d.AgentId))
            .Concat(SkillLocations.InstructionFiles(env).Select(f => f.AgentId))
            .OfType<string>();

        Assert.All(ids, id => Assert.Contains(KnownAgents.Core, a => a.Id == id));
    }

    [Fact]
    public void StateFile_OnMac_LivesInAppSupportState()
    {
        var env = TestData.Mac();

        var path = SkillLocations.StateFile(new KeelPaths(env), env);

        Assert.Equal("/Users/alex/Library/Application Support/AgentKeel/state/skill-links.json", path);
    }
}
