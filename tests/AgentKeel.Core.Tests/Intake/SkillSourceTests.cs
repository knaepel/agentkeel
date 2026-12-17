using AgentKeel.Core.Intake;

namespace AgentKeel.Core.Tests.Intake;

public class SkillSourceTests
{
    [Fact]
    public void Recognize_SkillsCliCommand_KeepsRepositoryAndSkill()
    {
        var result = Recognizer.Recognize("npx skills add https://github.com/example/skills --skill pdf");

        Assert.Equal(SnippetKind.SkillCommand, result.Kind);
        Assert.Equal("github.com", result.Source?.Git?.Host);
        Assert.Equal("example/skills", result.Source?.Git?.Repository);
        Assert.Equal(["pdf"], result.Source?.Only);
        Assert.True(result.Source?.SkillsOnly);
    }

    [Fact]
    public void Recognize_GitHubTreeUrl_KeepsRefAndPathUnsplit()
    {
        var result = Recognizer.Recognize("https://github.com/example/skills/tree/feature/new/skills/pdf");

        Assert.Equal("feature/new/skills/pdf", result.Source?.Git?.RefAndPath);
    }

    [Fact]
    public void Recognize_BlobUrlToSkillFile_PointsAtFolder()
    {
        var result = Recognizer.Recognize("https://github.com/example/skills/blob/main/skills/pdf/SKILL.md");

        Assert.Equal("main/skills/pdf", result.Source?.Git?.RefAndPath);
    }

    [Theory]
    [InlineData("example/skills@pdf", null, "pdf")]
    [InlineData("example/skills@v1.2.0", "v1.2.0", null)]
    [InlineData("example/skills#develop", "develop", null)]
    public void Parse_Shorthand_TellsSkillFromRef(string text, string? reference, string? skill)
    {
        var source = SkillSources.Parse(text);

        Assert.Equal(reference, source?.Git?.Ref);
        Assert.Equal(skill is null ? [] : [skill], source?.Only);
    }

    [Fact]
    public void Recognize_PluginMarketplaceAndInstall_CombinesBothLines()
    {
        var result = Recognizer.Recognize("""
            /plugin marketplace add example/agent-plugins
            /plugin install document-tools@example-plugins
            """);

        Assert.Equal("example/agent-plugins", result.Source?.Git?.Repository);
        Assert.Equal("document-tools", result.Source?.Plugin);
    }

    [Fact]
    public void Recognize_GhSkillInstallWithVersion_PinsRef()
    {
        var result = Recognizer.Recognize("gh skill install example/skills git-commit@v1.2.0");

        Assert.Equal("v1.2.0", result.Source?.Git?.Ref);
        Assert.Equal(["git-commit"], result.Source?.Only);
    }

    [Fact]
    public void Recognize_GitLabTreeUrl_SplitsProjectFromPath()
    {
        var result = Recognizer.Recognize("https://gitlab.com/example/group/skills/-/tree/main/review");

        Assert.Equal("example/group/skills", result.Source?.Git?.Repository);
        Assert.Equal("main/review", result.Source?.Git?.RefAndPath);
    }

    [Fact]
    public void Recognize_SkillMarkdown_IsSkillText()
    {
        var result = Recognizer.Recognize(TestData.SkillFile("release-notes"));

        Assert.Equal(SnippetKind.SkillText, result.Kind);
        Assert.Equal(SourceKind.SkillText, result.Source?.Kind);
    }
}
