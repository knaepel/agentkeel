namespace AgentKeel.Core.Tests;

internal static partial class TestData
{
    public const string GrokConfig = """
        disabled_mcp_servers = ["docs", "other"] # keep

        [mcp_servers.docs]
        url = "https://example.org/events"
        type = "sse"
        enabled = true
        startup_timeout_sec = 10

        [mcp_servers.docs.headers]
        X-Tenant = "example"

        [mcp_servers.files]
        command = "example"
        args = ["files"]

        [mcp_servers.files.env]
        MODE = "fast"
        """;
}
