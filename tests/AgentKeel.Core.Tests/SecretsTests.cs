using AgentKeel.Core.Mcp;
using AgentKeel.Core.Sync;

namespace AgentKeel.Core.Tests;

public class SecretsTests
{
    [Theory]
    [InlineData("API_TOKEN", "abc123")]
    [InlineData("DATABASE", "postgresql://app:s3cret@db.example.org/app")]
    [InlineData("ACCOUNTS_JSON", """{"a":{"user":"me","password":"hunter22"}}""")]
    public void LooksSecret_CredentialValues_AreDetected(string name, string value)
    {
        Assert.True(Secrets.LooksSecret(name, value));
    }

    [Theory]
    [InlineData("MODE", "fast")]
    [InlineData("API_TOKEN", "${API_TOKEN}")]
    [InlineData("API_TOKEN", "vault:files/API_TOKEN")]
    [InlineData("URL", "https://example.org/mcp")]
    [InlineData("Authorization", "Bearer ${API_TOKEN}")]
    public void LooksSecret_PlainValuesAndReferences_AreNotDetected(string name, string value)
    {
        Assert.False(Secrets.LooksSecret(name, value));
    }

    [Fact]
    public void MoveSecrets_ConnectionStringArgument_MovesWholeArgument()
    {
        var stored = new Dictionary<string, string>();
        var server = new McpServer
        {
            Name = "db",
            Command = "npx",
            Args = ["-y", "server-postgres", "postgresql://app:s3cret@db.example.org/app"],
            Env = new Dictionary<string, string> { ["ACCOUNTS"] = """{"password":"hunter22"}""", ["MODE"] = "fast" },
        };

        var moved = Importer.MoveSecrets(server, (s, n, v) => { stored[$"{s}/{n}"] = v; return $"vault:{s}/{n}"; });

        Assert.Equal(["-y", "server-postgres", "vault:db/ARG3"], moved.Args);
        Assert.Equal("vault:db/ACCOUNTS", moved.Env["ACCOUNTS"]);
        Assert.Equal("fast", moved.Env["MODE"]);
        Assert.Equal("postgresql://app:s3cret@db.example.org/app", stored["db/ARG3"]);
    }

    [Theory]
    [InlineData("--api-key=invented-key-1234", "--api-key=•••")]
    [InlineData("https://mcp.example.com/mcp?token=invented&mode=ro", "https://mcp.example.com/mcp?token=•••&mode=ro")]
    [InlineData("https://user:invented@db.example.org/app", "https://user:•••@db.example.org/app")]
    [InlineData("--api-key=${API_KEY}", "--api-key=${API_KEY}")]
    [InlineData("--access-mode=restricted", "--access-mode=restricted")]
    [InlineData("--keyboard=us", "--keyboard=us")]
    public void MaskText_CredentialInsideText_IsMaskedAndTheRestStays(string value, string expected) =>
        Assert.Equal(expected, Secrets.MaskText(value));

    [Fact]
    public void Redact_SecretInArgsAndUrl_NeverShows()
    {
        var stdio = TestData.StdioServer() with { Args = ["--api-key", "invented-key-1234", "--token=invented-5678", "--mode", "ro"] };
        var remote = TestData.HttpServer() with { Url = "https://mcp.example.com/mcp?api_key=invented-9012" };

        var text = string.Join(' ', Secrets.Redact(stdio).Args) + " " + Secrets.Redact(remote).Url;

        Assert.DoesNotContain("invented", text, StringComparison.Ordinal);
        Assert.Contains("--mode ro", text, StringComparison.Ordinal);
    }
}
