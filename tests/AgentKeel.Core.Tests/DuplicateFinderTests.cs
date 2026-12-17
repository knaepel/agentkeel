using AgentKeel.Core.Catalog;

namespace AgentKeel.Core.Tests;

public sealed class DuplicateFinderTests
{
    private static CatalogServer Entry(Core.Mcp.McpServer server) => new() { Server = server };

    [Fact]
    public void Find_SameUrlUnderTwoNames_ReportsThePair()
    {
        // Arrange
        CatalogServer[] servers = [Entry(TestData.HttpServer("docs")), Entry(TestData.HttpServer("handbook"))];

        // Act
        var pair = Assert.Single(DuplicateFinder.Find(servers));

        // Assert
        Assert.True(pair.SameTarget);
    }

    [Fact]
    public void Find_NameWithSuffix_ReportsThePair()
    {
        // Arrange
        CatalogServer[] servers = [Entry(TestData.HttpServer("tracker")), Entry(TestData.StdioServer("Tracker-old"))];

        // Act
        var pair = Assert.Single(DuplicateFinder.Find(servers));

        // Assert
        Assert.False(pair.SameTarget);
    }

    [Fact]
    public void Find_UnrelatedServers_ReportsNothing()
    {
        // Arrange
        CatalogServer[] servers = [Entry(TestData.HttpServer("docs")), Entry(TestData.StdioServer("files")), Entry(TestData.SseServer("db"))];

        // Act
        var pairs = DuplicateFinder.Find(servers);

        // Assert
        Assert.Empty(pairs);
    }
}
