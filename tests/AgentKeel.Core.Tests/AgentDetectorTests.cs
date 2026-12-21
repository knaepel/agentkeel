using AgentKeel.Core.Agents;

namespace AgentKeel.Core.Tests;

public class AgentDetectorTests
{
    [Fact]
    public void Detect_GrokHomeWithoutConfig_IsInstalled()
    {
        var env = TestData.Linux(("GROK_HOME", "/opt/grok"));

        var detected = Assert.Single(AgentDetector.Detect(env, [KnownAgents.Grok], path => path == "/opt/grok"));

        Assert.True(detected.Installed);
        Assert.False(detected.ConfigExists);
    }

    [Fact]
    public void Detect_FirstExistingCandidateWins()
    {
        var env = TestData.Linux();
        var jsonc = "/home/alex/.config/opencode/opencode.jsonc";

        var result = AgentDetector.Detect(env, [KnownAgents.OpenCode], path => path == jsonc);

        var detected = Assert.Single(result);
        Assert.True(detected.ConfigExists);
        Assert.True(detected.Installed);
        Assert.Equal(jsonc, detected.ConfigPath);
    }

    [Fact]
    public void Detect_InstalledAgentWithoutConfigFile_IsReportedAsInstalled()
    {
        var env = TestData.Linux();
        var configDirectory = "/home/alex/.config/opencode";

        var result = AgentDetector.Detect(env, [KnownAgents.OpenCode], path => path == configDirectory);

        var detected = Assert.Single(result);
        Assert.False(detected.ConfigExists);
        Assert.True(detected.Installed);
    }

    [Fact]
    public void Detect_NothingExists_ReportsPreferredPathAsMissing()
    {
        var env = TestData.Linux();

        var result = AgentDetector.Detect(env, [KnownAgents.OpenCode], _ => false);

        var detected = Assert.Single(result);
        Assert.False(detected.ConfigExists);
        Assert.False(detected.Installed);
        Assert.Equal("/home/alex/.config/opencode/opencode.json", detected.ConfigPath);
    }

    [Fact]
    public void Detect_NothingExists_ReturnsEveryCoreAgentInOrder()
    {
        var result = AgentDetector.Detect(TestData.Mac(), KnownAgents.All, _ => false);

        Assert.Equal(KnownAgents.Core.Select(a => a.Id), result.Select(r => r.Agent.Id));
    }
}
