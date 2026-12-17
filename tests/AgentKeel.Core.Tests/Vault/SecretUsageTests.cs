using AgentKeel.Core.Catalog;
using AgentKeel.Core.Mcp;
using AgentKeel.Core.Vault;

namespace AgentKeel.Core.Tests.Vault;

public sealed class SecretUsageTests
{
    [Fact]
    public void Uses_ReferencesInEnvAndHeaders_AreListedPerServer()
    {
        // Arrange
        CatalogServer[] servers =
        [
            new() { Server = TestData.StdioServer("files") with { Env = new Dictionary<string, string> { ["FILES_TOKEN"] = "vault:files/FILES_TOKEN" } } },
            new() { Server = TestData.HttpServer("docs") with { Headers = new Dictionary<string, string> { ["Authorization"] = "Bearer vault:docs/TOKEN" } } },
        ];

        // Act
        var uses = SecretUsage.Uses(servers);

        // Assert
        Assert.Equal(
            [
                new SecretUse("vault:files/FILES_TOKEN", "files", SecretField.Environment, "FILES_TOKEN"),
                new SecretUse("vault:docs/TOKEN", "docs", SecretField.Header, "Authorization"),
            ],
            uses);
    }

    [Fact]
    public void Plain_TokenInPlainText_IsReported()
    {
        // Arrange
        var server = TestData.StdioServer("files") with
        {
            Env = new Dictionary<string, string> { ["API_TOKEN"] = "plain-value-123", ["ROOT"] = "/srv" },
        };

        // Act
        var plain = SecretUsage.Plain([new CatalogServer { Server = server }]);

        // Assert
        Assert.Equal(new PlainSecret("files", SecretField.Environment, "API_TOKEN"), Assert.Single(plain));
    }

    [Fact]
    public void Plain_VariableReference_IsNotReported()
    {
        // Arrange
        var server = TestData.StdioServer("files");

        // Act
        var plain = SecretUsage.Plain([new CatalogServer { Server = server }]);

        // Assert
        Assert.Empty(plain);
    }
}
