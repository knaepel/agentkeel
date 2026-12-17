using System.Text.Json.Nodes;
using AgentKeel.Core.Agents;
using AgentKeel.Core.Mcp;

namespace AgentKeel.Core.Tests;

/// <summary>Read/write round trips for the non-core clients' formats. Fixtures follow each client's documentation.</summary>
public class ClientFormatTests
{
    private const string VsCodeFile = """
        {
          "inputs": [ { "type": "promptString", "id": "docs-key", "password": true } ],
          "servers": {
            "files": { "type": "stdio", "command": "npx", "args": ["-y", "example-files-server"], "env": { "API_TOKEN": "${env:FILES_TOKEN}" } },
            "docs": { "type": "http", "url": "https://mcp.example.com/mcp", "headers": { "Authorization": "Bearer ${input:docs-key}" } }
          },
          "sandbox": { "enabled": true }
        }
        """;

    [Fact]
    public void VsCode_Read_TranslatesEnvReferencesAndKeepsInputs()
    {
        var servers = OtherClients.VsCode.Format.Read(VsCodeFile);

        var files = servers.Single(s => s.Name == "files");
        Assert.Equal("${FILES_TOKEN}", files.Env["API_TOKEN"]);
        var docs = servers.Single(s => s.Name == "docs");
        Assert.Equal(McpTransport.Http, docs.Transport);
        Assert.Equal("Bearer ${input:docs-key}", docs.Headers["Authorization"]);
    }

    [Fact]
    public void VsCode_Write_KeepsUnknownKeysAndWritesType()
    {
        var written = OtherClients.VsCode.Format.Write(VsCodeFile, [TestData.StdioServer("new")], ["docs"]);

        var root = JsonNode.Parse(written)!.AsObject();
        Assert.NotNull(root["inputs"]);
        Assert.NotNull(root["sandbox"]);
        var entry = root["servers"]!["new"]!.AsObject();
        Assert.Equal("stdio", entry["type"]!.GetValue<string>());
        Assert.Equal("${env:FILES_TOKEN}", entry["env"]!["API_TOKEN"]!.GetValue<string>());
        Assert.Equal("${env:HOME_DIR}", entry["args"]![2]!.GetValue<string>());
        Assert.Null(root["servers"]!["docs"]);
    }

    [Fact]
    public void VsCode_RoundTrip_ReadsBackWhatWasWritten()
    {
        var format = OtherClients.VsCode.Format;
        var servers = new[] { TestData.StdioServer(), TestData.HttpServer(), TestData.SseServer() };

        var read = format.Read(format.Write(null, servers, []));

        Assert.Equal(servers.Select(s => s.DefinitionKey()), read.Select(s => s.DefinitionKey()));
    }

    [Fact]
    public void VsCode_WriteWithComments_IsRefused()
    {
        var jsonc = "// my servers\n" + VsCodeFile;

        Assert.Throws<McpConfigException>(() => OtherClients.VsCode.Format.Write(jsonc, [TestData.StdioServer()], []));
    }

    private const string GeminiFile = """
        {
          "theme": "Default",
          "mcpServers": {
            "files": { "command": "npx", "args": ["-y", "example-files-server"], "cwd": "./work", "trust": true },
            "docs": { "httpUrl": "https://mcp.example.com/mcp", "headers": { "Authorization": "Bearer ${DOCS_TOKEN}" }, "timeout": 30000 },
            "legacy": { "url": "https://legacy.example.com/sse" }
          }
        }
        """;

    [Fact]
    public void Gemini_Read_UrlKeyPicksTransport()
    {
        var servers = OtherClients.GeminiCli.Format.Read(GeminiFile).ToDictionary(s => s.Name);

        Assert.Equal(McpTransport.Stdio, servers["files"].Transport);
        Assert.Equal(McpTransport.Http, servers["docs"].Transport);
        Assert.Equal("https://mcp.example.com/mcp", servers["docs"].Url);
        Assert.Equal(McpTransport.Sse, servers["legacy"].Transport);
    }

    [Fact]
    public void Gemini_Write_UsesHttpUrlForHttpAndUrlForSse()
    {
        var written = OtherClients.GeminiCli.Format.Write(GeminiFile, [TestData.HttpServer(), TestData.SseServer()], []);

        var servers = JsonNode.Parse(written)!["mcpServers"]!;
        Assert.Equal("https://mcp.example.com/mcp", servers["docs"]!["httpUrl"]!.GetValue<string>());
        Assert.Null(servers["docs"]!["url"]);
        Assert.Null(servers["docs"]!["type"]);
        Assert.Equal(30000, servers["docs"]!["timeout"]!.GetValue<int>());
        Assert.Equal("https://legacy.example.com/sse", servers["legacy"]!["url"]!.GetValue<string>());
    }

    [Fact]
    public void Gemini_Write_KeepsUnknownKeys()
    {
        var written = OtherClients.GeminiCli.Format.Write(GeminiFile, [TestData.StdioServer()], []);

        var root = JsonNode.Parse(written)!;
        Assert.Equal("Default", root["theme"]!.GetValue<string>());
        Assert.True(root["mcpServers"]!["files"]!["trust"]!.GetValue<bool>());
        Assert.Equal("./work", root["mcpServers"]!["files"]!["cwd"]!.GetValue<string>());
    }

    [Fact]
    public void Gemini_RoundTrip_ReadsBackWhatWasWritten()
    {
        var format = OtherClients.GeminiCli.Format;
        var servers = new[] { TestData.StdioServer(), TestData.HttpServer(), TestData.SseServer() };

        var read = format.Read(format.Write(null, servers, []));

        Assert.Equal(servers.Select(s => s.DefinitionKey()), read.Select(s => s.DefinitionKey()));
    }

    [Fact]
    public void Gemini_WriteWithComments_IsRefused()
    {
        var jsonc = GeminiFile.Replace("\"theme\"", "/* look */ \"theme\"", StringComparison.Ordinal);

        Assert.Throws<McpConfigException>(() => OtherClients.GeminiCli.Format.Write(jsonc, [TestData.StdioServer()], []));
    }

    private const string ZedFile = """
        {
          "theme": "One Dark",
          "context_servers": {
            "flat": { "command": "npx", "args": ["-y", "example-files-server"], "env": { "API_TOKEN": "secret" } },
            "nested": { "source": "custom", "command": { "path": "uvx", "args": ["example-git-server"], "env": { "GIT_DIR": "/repo" } } },
            "remote": { "url": "https://mcp.example.com/mcp", "headers": { "Authorization": "Bearer token" } },
            "from-extension": { "settings": { "api_key": "x" } }
          }
        }
        """;

    [Fact]
    public void Zed_Read_UnderstandsFlatAndNestedShapes()
    {
        var servers = OtherClients.Zed.Format.Read(ZedFile).ToDictionary(s => s.Name);

        Assert.Equal("npx", servers["flat"].Command);
        Assert.Equal("uvx", servers["nested"].Command);
        Assert.Equal(["example-git-server"], servers["nested"].Args);
        Assert.Equal("/repo", servers["nested"].Env["GIT_DIR"]);
        Assert.Equal(McpTransport.Http, servers["remote"].Transport);
        Assert.False(servers.ContainsKey("from-extension"));
    }

    [Fact]
    public void Zed_Write_RewritesNestedEntryFlatAndKeepsUnknownKeys()
    {
        var update = TestData.StdioServer("nested");

        var written = OtherClients.Zed.Format.Write(ZedFile, [update], []);

        var root = JsonNode.Parse(written)!;
        var entry = root["context_servers"]!["nested"]!;
        Assert.Equal("npx", entry["command"]!.GetValue<string>());
        Assert.Equal("custom", entry["source"]!.GetValue<string>());
        Assert.Equal("One Dark", root["theme"]!.GetValue<string>());
        Assert.NotNull(root["context_servers"]!["from-extension"]);
    }

    [Fact]
    public void Zed_RoundTrip_ReadsBackWhatWasWritten()
    {
        var format = OtherClients.Zed.Format;
        var servers = new[] { TestData.StdioServer(), TestData.HttpServer() };

        var read = format.Read(format.Write(null, servers, []));

        Assert.Equal(servers.Select(s => s.DefinitionKey()), read.Select(s => s.DefinitionKey()));
    }

    [Fact]
    public void Zed_WriteWithComments_IsRefused()
    {
        var jsonc = "// Zed settings\n" + ZedFile;

        Assert.Throws<McpConfigException>(() => OtherClients.Zed.Format.Write(jsonc, [TestData.StdioServer()], []));
    }

    [Fact]
    public void Zed_ReadWithComments_Works()
    {
        var jsonc = "// Zed settings\n" + ZedFile;

        Assert.Equal(3, OtherClients.Zed.Format.Read(jsonc).Count);
    }

    private const string WindsurfFile = """
        {
          "mcpServers": {
            "docs": { "serverUrl": "https://mcp.example.com/mcp", "headers": { "Authorization": "Bearer ${env:DOCS_TOKEN}" }, "disabledTools": ["delete"] },
            "files": { "command": "npx", "args": ["-y", "example-files-server"], "disabled": true }
          }
        }
        """;

    [Fact]
    public void Windsurf_Read_UnderstandsServerUrlAndDisabled()
    {
        var servers = OtherClients.Windsurf.Format.Read(WindsurfFile).ToDictionary(s => s.Name);

        Assert.Equal(McpTransport.Http, servers["docs"].Transport);
        Assert.Equal("https://mcp.example.com/mcp", servers["docs"].Url);
        Assert.Equal("Bearer ${DOCS_TOKEN}", servers["docs"].Headers["Authorization"]);
        Assert.False(servers["files"].Enabled);
    }

    [Fact]
    public void Windsurf_Write_UsesServerUrlDisabledAndKeepsUnknownKeys()
    {
        var disabled = TestData.HttpServer() with { Enabled = false };

        var written = OtherClients.Windsurf.Format.Write(WindsurfFile, [disabled], []);

        var entry = JsonNode.Parse(written)!["mcpServers"]!["docs"]!;
        Assert.Equal("https://mcp.example.com/mcp", entry["serverUrl"]!.GetValue<string>());
        Assert.Null(entry["url"]);
        Assert.Null(entry["type"]);
        Assert.True(entry["disabled"]!.GetValue<bool>());
        Assert.Null(entry["enabled"]);
        Assert.Equal("Bearer ${env:DOCS_TOKEN}", entry["headers"]!["Authorization"]!.GetValue<string>());
        Assert.NotNull(entry["disabledTools"]);
    }

    [Fact]
    public void Windsurf_RoundTrip_ReadsBackWhatWasWritten()
    {
        var format = OtherClients.Windsurf.Format;
        var servers = new[] { TestData.StdioServer(), TestData.HttpServer(), TestData.SseServer() };

        var read = format.Read(format.Write(null, servers, []));

        Assert.Equal(servers.Select(s => s.DefinitionKey()), read.Select(s => s.DefinitionKey()));
    }

    [Fact]
    public void Windsurf_WriteWithComments_IsRefused()
    {
        var jsonc = WindsurfFile.Replace("\"mcpServers\"", "// servers\n\"mcpServers\"", StringComparison.Ordinal);

        Assert.Throws<McpConfigException>(() => OtherClients.Windsurf.Format.Write(jsonc, [TestData.StdioServer()], []));
    }

    [Fact]
    public void Cline_Read_UrlWithoutTypeIsSse()
    {
        const string file = """{ "mcpServers": { "old": { "url": "https://legacy.example.com/sse" } } }""";

        var server = Assert.Single(OtherClients.Cline.Format.Read(file));

        Assert.Equal(McpTransport.Sse, server.Transport);
    }

    [Fact]
    public void Cline_Write_RemoteGetsStreamableHttpType()
    {
        var written = OtherClients.Cline.Format.Write(null, [TestData.HttpServer(), TestData.StdioServer()], []);

        var servers = JsonNode.Parse(written)!["mcpServers"]!;
        Assert.Equal("streamableHttp", servers["docs"]!["type"]!.GetValue<string>());
        Assert.Null(servers["files"]!["type"]);
    }

    [Fact]
    public void RooCode_Write_RemoteGetsStreamableHttpType()
    {
        var written = OtherClients.RooCode.Format.Write(null, [TestData.HttpServer()], []);

        Assert.Equal("streamable-http", JsonNode.Parse(written)!["mcpServers"]!["docs"]!["type"]!.GetValue<string>());
    }

    [Fact]
    public void Amp_Write_UsesDottedRootKey()
    {
        const string file = """{ "amp.dangerouslyAllowAll": false }""";

        var written = OtherClients.Amp.Format.Write(file, [TestData.StdioServer()], []);

        var root = JsonNode.Parse(written)!;
        Assert.NotNull(root["amp.mcpServers"]!["files"]);
        Assert.False(root["amp.dangerouslyAllowAll"]!.GetValue<bool>());
        Assert.Single(OtherClients.Amp.Format.Read(written));
    }
}
