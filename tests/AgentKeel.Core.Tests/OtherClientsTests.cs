using AgentKeel.Core.Agents;
using AgentKeel.Core.Environment;

namespace AgentKeel.Core.Tests;

public class OtherClientsTests
{
    public static TheoryData<string, HostEnvironment, string> PreferredPaths => new()
    {
        { "cursor", TestData.Linux(), "/home/alex/.cursor/mcp.json" },
        { "cursor", TestData.Windows(), @"C:\Users\alex\.cursor\mcp.json" },
        { "vscode", TestData.Linux(), "/home/alex/.config/Code/User/mcp.json" },
        { "vscode", TestData.Linux(("XDG_CONFIG_HOME", "/xdg")), "/xdg/Code/User/mcp.json" },
        { "vscode", TestData.Mac(), "/Users/alex/Library/Application Support/Code/User/mcp.json" },
        { "vscode", TestData.Windows(("APPDATA", @"D:\Roaming")), @"D:\Roaming\Code\User\mcp.json" },
        { "gemini-cli", TestData.Mac(), "/Users/alex/.gemini/settings.json" },
        { "gemini-cli", TestData.Windows(), @"C:\Users\alex\.gemini\settings.json" },
        { "junie", TestData.Linux(), "/home/alex/.junie/mcp/mcp.json" },
        { "junie", TestData.Windows(), @"C:\Users\alex\.junie\mcp\mcp.json" },
        { "windsurf", TestData.Mac(), "/Users/alex/.codeium/windsurf/mcp_config.json" },
        { "windsurf", TestData.Windows(), @"C:\Users\alex\.codeium\windsurf\mcp_config.json" },
        { "kiro", TestData.Linux(), "/home/alex/.kiro/settings/mcp.json" },
        { "kiro", TestData.Windows(), @"C:\Users\alex\.kiro\settings\mcp.json" },
        { "lm-studio", TestData.Mac(), "/Users/alex/.lmstudio/mcp.json" },
        { "lm-studio", TestData.Windows(), @"C:\Users\alex\.lmstudio\mcp.json" },
        { "zed", TestData.Linux(), "/home/alex/.config/zed/settings.json" },
        { "zed", TestData.Linux(("XDG_CONFIG_HOME", "/xdg")), "/xdg/zed/settings.json" },
        { "zed", TestData.Mac(), "/Users/alex/.config/zed/settings.json" },
        { "zed", TestData.Windows(), @"C:\Users\alex\AppData\Roaming\Zed\settings.json" },
        { "cline", TestData.Linux(), "/home/alex/.config/Code/User/globalStorage/saoudrizwan.claude-dev/settings/cline_mcp_settings.json" },
        { "cline", TestData.Mac(), "/Users/alex/Library/Application Support/Code/User/globalStorage/saoudrizwan.claude-dev/settings/cline_mcp_settings.json" },
        { "cline", TestData.Windows(), @"C:\Users\alex\AppData\Roaming\Code\User\globalStorage\saoudrizwan.claude-dev\settings\cline_mcp_settings.json" },
        { "roo-code", TestData.Linux(), "/home/alex/.config/Code/User/globalStorage/rooveterinaryinc.roo-cline/settings/mcp_settings.json" },
        { "roo-code", TestData.Windows(), @"C:\Users\alex\AppData\Roaming\Code\User\globalStorage\rooveterinaryinc.roo-cline\settings\mcp_settings.json" },
        { "amp", TestData.Linux(), "/home/alex/.config/amp/settings.json" },
        { "amp", TestData.Windows(), @"C:\Users\alex\.config\amp\settings.json" },
    };

    [Theory]
    [MemberData(nameof(PreferredPaths))]
    public void PreferredPath_FollowsPlatformRules(string clientId, HostEnvironment env, string expected)
    {
        var client = OtherClients.All.Single(a => a.Id == clientId);

        var actual = client.McpConfigCandidates(env)[0];

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Cline_WithoutExtensionFile_FallsBackToCliFile()
    {
        var env = TestData.Linux();
        var cli = "/home/alex/.cline/data/settings/cline_mcp_settings.json";

        var result = AgentDetector.Detect(env, [OtherClients.Cline], path => path == cli);

        Assert.Equal(cli, Assert.Single(result).ConfigPath);
    }

    [Fact]
    public void All_AreNotCore()
    {
        Assert.All(OtherClients.All, client => Assert.False(client.Core));
    }

    [Fact]
    public void Detect_MissingOtherClient_IsHidden()
    {
        var result = AgentDetector.Detect(TestData.Linux(), [KnownAgents.Pi, OtherClients.Cursor], _ => false);

        Assert.Equal(["pi"], result.Select(r => r.Agent.Id));
    }

    [Fact]
    public void Detect_ExistingOtherClient_IsShown()
    {
        var result = AgentDetector.Detect(TestData.Linux(), [OtherClients.Cursor], path => path == "/home/alex/.cursor/mcp.json");

        Assert.True(Assert.Single(result).ConfigExists);
    }
}
