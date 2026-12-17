using AgentKeel.Core.Environment;
using AgentKeel.Core.Mcp;

namespace AgentKeel.Core.Tests;

internal static partial class TestData
{
    public const string LinuxHome = "/home/alex";
    public const string MacHome = "/Users/alex";
    public const string WindowsHome = @"C:\Users\alex";

    public static HostEnvironment Linux(params (string Name, string Value)[] variables) =>
        new(HostPlatform.Linux, LinuxHome, Lookup(variables));

    public static HostEnvironment Mac(params (string Name, string Value)[] variables) =>
        new(HostPlatform.MacOS, MacHome, Lookup(variables));

    public static HostEnvironment Windows(params (string Name, string Value)[] variables) =>
        new(HostPlatform.Windows, WindowsHome, Lookup(variables));

    /// <summary>A minimal valid <c>SKILL.md</c>.</summary>
    public static string SkillFile(string name, string description = "Does one thing well.") =>
        $"---\nname: {name}\ndescription: {description}\n---\n\n# {name}\n";

    public static McpServer StdioServer(string name = "files") => new()
    {
        Name = name,
        Command = "npx",
        Args = ["-y", "example-files-server", "${HOME_DIR}"],
        Env = new Dictionary<string, string> { ["API_TOKEN"] = "${FILES_TOKEN}" },
    };

    public static McpServer HttpServer(string name = "docs") => new()
    {
        Name = name,
        Transport = McpTransport.Http,
        Url = "https://mcp.example.com/mcp",
        Headers = new Dictionary<string, string> { ["Authorization"] = "Bearer ${DOCS_TOKEN}" },
    };

    public static McpServer OAuthServer(OAuthClient? client = null) =>
        HttpServer() with { Headers = new Dictionary<string, string>(), UsesOAuth = true, OAuthClient = client };

    public static OAuthClient Client(string id = "example-mcp-client", int? port = 8975) => new(id, port);

    public static McpServer SseServer(string name = "legacy") => new()
    {
        Name = name,
        Transport = McpTransport.Sse,
        Url = "https://legacy.example.com/sse",
    };

    public static McpServer VaultServer(bool remote = false) => remote
        ? HttpServer() with { Headers = new Dictionary<string, string> { ["Authorization"] = "vault:docs/TOKEN" } }
        : StdioServer() with { Env = new Dictionary<string, string> { ["TOKEN"] = "vault:files/TOKEN" } };

    private static Func<string, string?> Lookup((string Name, string Value)[] variables)
    {
        var map = variables.ToDictionary(v => v.Name, v => v.Value);
        return name => map.GetValueOrDefault(name);
    }
}
