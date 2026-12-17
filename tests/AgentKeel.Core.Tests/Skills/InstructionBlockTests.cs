using AgentKeel.Core.Skills;

namespace AgentKeel.Core.Tests.Skills;

public class InstructionBlockTests
{
    private const string Body = "## Shared skills\n\n- Edit them in the catalog.";

    private static string Block(string body = Body) => $"{InstructionBlock.Begin}\n{body}\n{InstructionBlock.End}";

    [Fact]
    public void Apply_EmptyFile_WritesOnlyTheBlock()
    {
        var result = InstructionBlock.Apply(string.Empty, Body);

        Assert.Equal(Block() + "\n", result);
    }

    [Fact]
    public void Apply_UserText_AppendsBlockAndKeepsText()
    {
        var result = InstructionBlock.Apply("# Mine\n\nRule one.\n", Body);

        Assert.Equal("# Mine\n\nRule one.\n\n" + Block() + "\n", result);
    }

    [Fact]
    public void Apply_ExistingBlock_ReplacesOnlyTheBlock()
    {
        var content = "Before\n\n" + Block("old") + "\n\nAfter\n";

        var result = InstructionBlock.Apply(content, Body);

        Assert.Equal("Before\n\n" + Block() + "\n\nAfter\n", result);
    }

    [Fact]
    public void Apply_SameBodyTwice_IsIdempotent()
    {
        var once = InstructionBlock.Apply("Before\n", Body);

        var twice = InstructionBlock.Apply(once, Body);

        Assert.Equal(once, twice);
    }

    [Theory]
    [InlineData("<!-- agentkeel:begin -->\nno end\n")]
    [InlineData("<!-- agentkeel:end -->\n<!-- agentkeel:begin -->\n")]
    [InlineData("<!-- agentkeel:begin -->\n<!-- agentkeel:end -->\n<!-- agentkeel:begin -->\n<!-- agentkeel:end -->\n")]
    public void Apply_MalformedMarkers_Throws(string content)
    {
        Assert.Throws<FormatException>(() => InstructionBlock.Apply(content, Body));
    }
}
