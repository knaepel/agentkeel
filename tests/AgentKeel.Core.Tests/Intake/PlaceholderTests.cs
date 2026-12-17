using AgentKeel.Core.Intake;
using AgentKeel.Core.Mcp;

namespace AgentKeel.Core.Tests.Intake;

public class PlaceholderTests
{
    [Fact]
    public void Complete_SecretPlaceholderInHeader_StoresWholeValueInVault()
    {
        var draft = Drafts.Create(TestData.HttpServer() with { Headers = new Dictionary<string, string> { ["Authorization"] = "Bearer <token>" } });
        var stored = new Dictionary<string, string>();

        var server = Drafts.Complete(draft, "docs", ["abc123"], (s, n, v) => { stored[$"{s}/{n}"] = v; return $"vault:{s}/{n}"; });

        Assert.Equal("vault:docs/HEADER_AUTHORIZATION", server.Headers["Authorization"]);
        Assert.Equal("Bearer abc123", stored["docs/HEADER_AUTHORIZATION"]);
    }

    [Fact]
    public void Complete_OptionalReferenceLeftEmpty_KeepsReference()
    {
        var draft = Drafts.Create(TestData.HttpServer());

        var server = Drafts.Complete(draft, "docs", [null], null);

        Assert.True(Assert.Single(draft.Missing).Optional);
        Assert.Equal("Bearer ${DOCS_TOKEN}", server.Headers["Authorization"]);
        Assert.Empty(Drafts.StillMissing(draft, [null]));
    }

    [Fact]
    public void StillMissing_RequiredPlaceholderEmpty_IsReported()
    {
        var draft = Drafts.Create(TestData.StdioServer() with { Env = new Dictionary<string, string> { ["API_KEY"] = "YOUR_API_KEY" } });

        Assert.Single(Drafts.StillMissing(draft, [string.Empty]));
    }

    [Fact]
    public void Scan_ArgumentAfterOption_IsNamedAfterOption()
    {
        var draft = Drafts.Create(TestData.StdioServer() with { Args = ["-y", "@example/docs-mcp", "--api-key", "YOUR_API_KEY"], Env = new Dictionary<string, string>() });

        var missing = Assert.Single(draft.Missing);
        Assert.Equal(SlotKind.Argument, missing.Kind);
        Assert.Equal("API_KEY", missing.Name);
        Assert.Equal(3, missing.Index);
        Assert.True(missing.Secret);
    }

    [Fact]
    public void Scan_PlaceholderInHost_AsksForUrl()
    {
        var draft = Drafts.Create(new McpServer { Name = "wiki", Transport = McpTransport.Http, Url = "https://your-domain.example.net/mcp" });

        var missing = Assert.Single(draft.Missing);
        Assert.Equal(SlotKind.Url, missing.Kind);
        Assert.Equal("https://", missing.Before);
        Assert.Equal(".example.net/mcp", missing.After);
    }

    [Theory]
    [InlineData("${env:TOKEN}", "${TOKEN}")]
    [InlineData("{env:TOKEN}", "${TOKEN}")]
    [InlineData("Bearer $TOKEN", "Bearer ${TOKEN}")]
    [InlineData("$env:TOKEN", "${TOKEN}")]
    [InlineData("${TOKEN}", "${TOKEN}")]
    public void NormalizeReferences_AnyDialect_BecomesStandard(string value, string expected)
    {
        Assert.Equal(expected, Placeholders.NormalizeReferences(value));
    }

    [Theory]
    [InlineData("@modelcontextprotocol/server-github", "github")]
    [InlineData("@example/files-mcp@latest", "files")]
    [InlineData("@playwright/mcp@latest", "playwright")]
    [InlineData("mcp-server-fetch", "fetch")]
    public void FromPackage_StripsScopeAndAffixes(string package, string name)
    {
        Assert.Equal(name, ServerNames.FromPackage(package));
    }

    [Theory]
    [InlineData("https://mcp.example.com/mcp", "example")]
    [InlineData("https://api.notes.example.org/v1/mcp", "example")]
    [InlineData("http://localhost:3000/files/mcp", "files")]
    public void FromUrl_PicksMeaningfulLabel(string url, string name)
    {
        Assert.Equal(name, ServerNames.FromUrl(url));
    }

    [Fact]
    public void Unique_TakenName_AppendsNumber()
    {
        Assert.Equal("files-2", ServerNames.Unique("files", new HashSet<string> { "files" }));
    }
}
