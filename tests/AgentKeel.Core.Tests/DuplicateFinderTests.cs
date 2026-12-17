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

    [Fact]
    public void Find_SameProgramForTwoAccounts_ReportsNothing()
    {
        // Arrange: one mail server per mailbox, told apart only by what they are started with.
        CatalogServer[] servers =
        [
            Entry(TestData.StdioServer("work-mail") with { Env = new Dictionary<string, string> { ["MAIL_USER"] = "vault:work-mail/USER" } }),
            Entry(TestData.StdioServer("home-mail") with { Env = new Dictionary<string, string> { ["MAIL_USER"] = "vault:home-mail/USER" } }),
        ];

        // Act
        var pairs = DuplicateFinder.Find(servers);

        // Assert
        Assert.Empty(pairs);
    }

    [Fact]
    public void Find_NameWithSuffixForAnotherInstance_ReportsNothing()
    {
        CatalogServer[] servers =
        [
            Entry(TestData.StdioServer("metrics") with { Env = new Dictionary<string, string> { ["METRICS_URL"] = "https://metrics.example.org" } }),
            Entry(TestData.StdioServer("metrics-lab") with { Env = new Dictionary<string, string> { ["METRICS_URL"] = "https://lab.example.org" } }),
        ];

        Assert.Empty(DuplicateFinder.Find(servers));
    }

    [Fact]
    public void Find_SimilarNamesOnDifferentHosts_ReportsNothing()
    {
        CatalogServer[] servers =
        [
            Entry(TestData.HttpServer("tracker") with { Url = "https://tracker.example.org/mcp", Headers = new Dictionary<string, string>() }),
            Entry(TestData.HttpServer("tracker-lab") with { Url = "https://lab.example.org/mcp", Headers = new Dictionary<string, string>() }),
        ];

        Assert.Empty(DuplicateFinder.Find(servers));
    }

    [Fact]
    public void Find_SameProgramWithTheSameSettings_ReportsThePair()
    {
        CatalogServer[] servers = [Entry(TestData.StdioServer("files")), Entry(TestData.StdioServer("documents"))];

        Assert.True(Assert.Single(DuplicateFinder.Find(servers)).SameTarget);
    }
}
