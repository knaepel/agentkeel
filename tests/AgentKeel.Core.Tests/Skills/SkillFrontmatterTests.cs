using AgentKeel.Core.Skills;

namespace AgentKeel.Core.Tests.Skills;

public class SkillFrontmatterTests
{
    [Fact]
    public void Validate_ValidHeader_HasNoProblems()
    {
        var content = TestData.SkillFile("review");

        var problems = SkillFrontmatter.Validate(content, "review");

        Assert.Empty(problems);
    }

    [Fact]
    public void Parse_QuotedValuesAndNestedMetadata_ReadsFlatKeys()
    {
        var content = "---\nname: \"review\"\ndescription: 'Reviews: diffs and files.'\nmetadata:\n  owner: team\n# comment\n---\nBody";

        var (frontmatter, problems) = SkillFrontmatter.Parse(content);

        Assert.Empty(problems);
        Assert.Equal("review", frontmatter!.Name);
        Assert.Equal("Reviews: diffs and files.", frontmatter.Description);
        Assert.False(frontmatter.Values.ContainsKey("owner"));
    }

    [Fact]
    public void Validate_NameDiffersFromFolder_ReportsMismatch()
    {
        var content = TestData.SkillFile("review");

        var problems = SkillFrontmatter.Validate(content, "review-old");

        Assert.Contains(problems, p => p.Contains("folder is 'review-old'", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("---\nname: review\n---\n", "'description' is missing")]
    [InlineData("---\nname: review\ndescription:\n---\n", "'description' is missing")]
    [InlineData("---\ndescription: Reviews.\n---\n", "'name' is missing")]
    [InlineData("---\nname: review\ndescription: >\n  Reviews\n  code.\n---\n", "single line")]
    [InlineData("---\nname: review\ndescription: Reviews.\n  and more\n---\n", "single line")]
    [InlineData("# review\n", "must start with a '---' line")]
    [InlineData("---\nname: review\ndescription: Reviews.\n", "not closed")]
    [InlineData("---\nname: review\nname: review\ndescription: Reviews.\n---\n", "duplicate key")]
    [InlineData("---\nname: review\njust text\ndescription: Reviews.\n---\n", "expected 'key: value'")]
    public void Validate_InvalidHeader_ReportsProblem(string content, string expected)
    {
        var problems = SkillFrontmatter.Validate(content, "review");

        Assert.Contains(problems, p => p.Contains(expected, StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_DescriptionTooLong_ReportsLength()
    {
        var content = TestData.SkillFile("review", new string('x', SkillFrontmatter.MaxDescriptionLength + 1));

        var problems = SkillFrontmatter.Validate(content, "review");

        Assert.Contains(problems, p => p.Contains("at most 1024", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_DescriptionAtLimit_IsValid()
    {
        var content = TestData.SkillFile("review", new string('x', SkillFrontmatter.MaxDescriptionLength));

        var problems = SkillFrontmatter.Validate(content, "review");

        Assert.Empty(problems);
    }

    [Fact]
    public void Validate_WindowsLineEndings_IsValid()
    {
        var content = TestData.SkillFile("review").Replace("\n", "\r\n", StringComparison.Ordinal);

        var problems = SkillFrontmatter.Validate(content, "review");

        Assert.Empty(problems);
    }
}
