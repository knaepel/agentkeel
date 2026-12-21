using AgentKeel.Core.Agents;
using AgentKeel.Core.Mcp;

namespace AgentKeel.Core.Tests;

public class FormatTests
{
    private static readonly McpServer Stdio = new()
    {
        Name = "files",
        Command = "npx",
        Args = ["-y", "@example/files-mcp"],
        Env = new Dictionary<string, string> { ["FILES_TOKEN"] = "${FILES_TOKEN}", ["MODE"] = "fast" },
    };

    private static readonly McpServer Remote = new()
    {
        Name = "tickets",
        Transport = McpTransport.Http,
        Url = "https://tickets.example.org/mcp",
        Headers = new Dictionary<string, string> { ["Authorization"] = "Bearer ${TICKETS_TOKEN}", ["X-Tenant"] = "a1" },
    };

    public static TheoryData<string> CoreAgents => new(KnownAgents.Core.Select(a => a.Id));

    [Theory]
    [MemberData(nameof(CoreAgents))]
    public void Write_ThenRead_ReturnsSameDefinitions(string agentId)
    {
        var format = KnownAgents.Core.Single(a => a.Id == agentId).Format;
        var servers = new[] { Stdio, Remote }.Where(format.Capabilities.Supports).ToList();

        var content = format.Write(null, servers, []);
        var read = format.Read(content);

        Assert.Equal(
            servers.Select(s => s.DefinitionKey()).Order(),
            read.Select(s => s.DefinitionKey()).Order());
    }

    [Theory]
    [InlineData("codex")]
    [InlineData("grok")]
    public void Toml_update_preserves_unknown_quoted_and_dotted_keys(string agentId)
    {
        var format = KnownAgents.Core.Single(a => a.Id == agentId).Format;
        const string content = """
            [mcp_servers.files]
            "command" = "old"
            env.MODE = "slow"
            "custom.option" = 42
            vendor.option = true
            """;

        var written = format.Write(content, [Stdio], []);

        Assert.Contains("\"custom.option\" = 42", written);
        Assert.Contains("vendor.option = true", written);
        Assert.True(Assert.Single(format.Read(written)).Satisfies(Stdio));
    }

    [Theory]
    [InlineData("codex")]
    [InlineData("grok")]
    public void Toml_writer_handles_spaced_tables_and_preserves_unrelated_tables(string agentId)
    {
        var format = KnownAgents.Core.Single(a => a.Id == agentId).Format;
        const string content = """
            [ mcp_servers . files ]
            command = "old"
            [ mcp_servers . files . env ]
            MODE = "slow"
            [ mcp_servers . files . vendor ]
            option = true
            ["other]table"]
            command = "keep"
            """;

        var updated = format.Write(content, [Stdio], []);
        Assert.True(Assert.Single(format.Read(updated)).Satisfies(Stdio));
        Assert.Contains("option = true", updated);
        Assert.Contains("command = \"keep\"", updated);

        var removed = format.Write(content, [], ["files"]);
        Assert.Empty(format.Read(removed));
        Assert.Contains("command = \"keep\"", removed);
    }

    [Theory]
    [InlineData("codex")]
    [InlineData("grok")]
    public void Toml_writer_refuses_incomplete_removal_of_an_inline_server(string agentId)
    {
        var format = KnownAgents.Core.Single(a => a.Id == agentId).Format;
        const string content = "mcp_servers = { files = { command = \"old\" } }";
        Assert.Throws<McpConfigException>(() => format.Write(content, [], ["files"]));
    }

    [Fact]
    public void ClaudeCode_Write_KeepsUnrelatedKeysAndServers()
    {
        var content = """
            {
              "numStartups": 42,
              "mcpServers": {
                "other": { "type": "stdio", "command": "other-mcp" },
                "files": { "type": "stdio", "command": "old", "timeout": 30 }
              },
              "projects": { "/repo": { "mcpServers": {} } }
            }
            """;

        var result = KnownAgents.ClaudeCode.Format.Write(content, [Stdio], []);

        Assert.Contains("\"numStartups\": 42", result, StringComparison.Ordinal);
        Assert.Contains("\"projects\"", result, StringComparison.Ordinal);
        Assert.Contains("other-mcp", result, StringComparison.Ordinal);
        Assert.Contains("\"timeout\": 30", result, StringComparison.Ordinal);
        Assert.DoesNotContain("\"old\"", result, StringComparison.Ordinal);
    }

    [Fact]
    public void ClaudeCode_Write_RemovesNamedServer()
    {
        var content = """{ "mcpServers": { "files": { "command": "x" }, "keep": { "command": "y" } } }""";

        var result = KnownAgents.ClaudeCode.Format.Read(KnownAgents.ClaudeCode.Format.Write(content, [], ["files"]));

        Assert.Equal(["keep"], result.Select(s => s.Name));
    }

    [Fact]
    public void OpenCode_Write_FileWithComments_IsRefused()
    {
        var content = """
            {
              // personal settings
              "mcp": {}
            }
            """;

        Assert.Throws<McpConfigException>(() => KnownAgents.OpenCode.Format.Write(content, [Stdio], []));
    }

    [Fact]
    public void OpenCode_Read_TranslatesEnvReferences()
    {
        var content = """
            { "mcp": { "servers": { "files": { "type": "local", "command": ["npx", "-y", "pkg"], "environment": { "T": "{env:FILES_TOKEN}" } } } } }
            """;

        var server = Assert.Single(KnownAgents.OpenCode.Format.Read(content));

        Assert.Equal("npx", server.Command);
        Assert.Equal(["-y", "pkg"], server.Args);
        Assert.Equal("${FILES_TOKEN}", server.Env["T"]);
    }

    [Fact]
    public void OpenCode_Read_DoesNotTreatTimeoutAsAServer()
    {
        var content = """
            {
              "mcp": {
                "timeout": { "startup": 45000 },
                "servers": { "files": { "type": "local", "command": ["npx"] } }
              }
            }
            """;

        var server = Assert.Single(KnownAgents.OpenCode.Format.Read(content));

        Assert.Equal("files", server.Name);
    }

    [Fact]
    public void OpenCode_Read_KeepsServersFromTheV1Shape()
    {
        var content = """
            { "mcp": { "files": { "type": "local", "command": ["npx"] } } }
            """;

        Assert.Equal("files", Assert.Single(KnownAgents.OpenCode.Format.Read(content)).Name);
    }

    [Fact]
    public void OpenCode_Write_MovesALegacyEntryIntoTheServersObject()
    {
        var content = """
            { "mcp": { "files": { "type": "local", "command": ["old"] } } }
            """;

        var result = KnownAgents.OpenCode.Format.Write(content, [TestData.StdioServer()], []);

        Assert.Contains("\"servers\": {", result, StringComparison.Ordinal);
        Assert.Equal("files", Assert.Single(KnownAgents.OpenCode.Format.Read(result)).Name);
        Assert.DoesNotContain("\"old\"", result, StringComparison.Ordinal);
    }

    [Fact]
    public void OpenCode_Read_DisabledServerIsReportedAsDisabled()
    {
        var content = """
            { "mcp": { "servers": { "files": { "type": "local", "command": ["npx"], "disabled": true } } } }
            """;

        Assert.False(Assert.Single(KnownAgents.OpenCode.Format.Read(content)).Enabled);
    }

    [Fact]
    public void OpenCode_Write_WritesServersUnderMcpAndKeepsTheOtherKeysThere()
    {
        var content = """
            { "mcp": { "timeout": { "startup": 45000 }, "servers": { "old": { "type": "local", "command": ["keep"] } } } }
            """;

        var result = KnownAgents.OpenCode.Format.Write(content, [TestData.StdioServer()], ["old"]);

        Assert.Contains("\"timeout\": {", result, StringComparison.Ordinal);
        Assert.Contains("\"servers\": {", result, StringComparison.Ordinal);
        Assert.DoesNotContain("\"old\"", result, StringComparison.Ordinal);
        Assert.Contains("\"files\"", result, StringComparison.Ordinal);
        Assert.Equal("files", Assert.Single(KnownAgents.OpenCode.Format.Read(result)).Name);
    }

    [Fact]
    public void OpenCode_Write_DisabledServerGetsDisabledKey()
    {
        var result = KnownAgents.OpenCode.Format.Write(null, [TestData.StdioServer() with { Enabled = false }], []);

        Assert.Contains("\"disabled\": true", result, StringComparison.Ordinal);
        Assert.False(Assert.Single(KnownAgents.OpenCode.Format.Read(result)).Enabled);
    }

    [Fact]
    public void OpenCode_Write_EnabledServerDoesNotKeepAStaleDisabledKey()
    {
        var content = """
            { "mcp": { "servers": { "files": { "type": "local", "command": ["old"], "disabled": true } } } }
            """;

        var result = KnownAgents.OpenCode.Format.Write(content, [TestData.StdioServer()], []);

        Assert.DoesNotContain("\"disabled\"", result, StringComparison.Ordinal);
        Assert.True(Assert.Single(KnownAgents.OpenCode.Format.Read(result)).Enabled);
    }

    [Fact]
    public void Codex_Write_KeepsCommentsOtherTablesAndUnmanagedKeys()
    {
        var content = """
            # my settings
            model = "some-model"

            [mcp_servers.files]
            command = "old"
            startup_timeout_sec = 20

            [mcp_servers.files.env]
            OLD = "1"

            [mcp_servers.keep]
            command = "keep-mcp"

            [projects."/repo"]
            trust_level = "trusted"
            """;

        var result = KnownAgents.Codex.Format.Write(content, [Stdio], []);

        Assert.Contains("# my settings", result, StringComparison.Ordinal);
        Assert.Contains("startup_timeout_sec = 20", result, StringComparison.Ordinal);
        Assert.Contains("[mcp_servers.keep]", result, StringComparison.Ordinal);
        Assert.Contains("trust_level = \"trusted\"", result, StringComparison.Ordinal);
        Assert.DoesNotContain("OLD", result, StringComparison.Ordinal);
        var files = KnownAgents.Codex.Format.Read(result).Single(s => s.Name == "files");
        Assert.Equal(Stdio.DefinitionKey(), files.DefinitionKey());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Codex_Write_TableWithoutDotAfterAServer_StaysWhole(bool remove)
    {
        // Arrange
        const string content = """
            [mcp_servers.files]
            command = "old"

            [mcp_servers.files.env]
            ROOT = "/data"

            [tui]
            notifications = true
            command = "kept"

            [[profiles]] # work
            name = "work"
            """;

        // Act
        var result = remove
            ? KnownAgents.Codex.Format.Write(content, [], ["files"])
            : KnownAgents.Codex.Format.Write(content, [Stdio], []);

        // Assert
        var root = Tomlyn.TomlSerializer.Deserialize<Tomlyn.Model.TomlTable>(result)!;
        var tui = (Tomlyn.Model.TomlTable)root["tui"];
        Assert.Equal(true, tui["notifications"]);
        Assert.Equal("kept", tui["command"]);
        Assert.Contains("[[profiles]] # work", result, StringComparison.Ordinal);
        Assert.Equal(remove ? 0 : 1, KnownAgents.Codex.Format.Read(result).Count);
    }

    [Fact]
    public void Codex_Write_UnmanagedValueOverSeveralLines_IsKeptWhole()
    {
        const string content = """
            [mcp_servers.files]
            command = "old"
            # only the read tools
            enabled_tools = [
              "read", # [not.a.table]
              "list",
            ]
            notes = '''
            [mcp_servers.files]
            command = "inside a string"
            '''
            """;

        var result = KnownAgents.Codex.Format.Write(content, [Stdio], []);

        var root = Tomlyn.TomlSerializer.Deserialize<Tomlyn.Model.TomlTable>(result)!;
        var files = (Tomlyn.Model.TomlTable)((Tomlyn.Model.TomlTable)root["mcp_servers"])["files"];
        Assert.Equal(2, ((Tomlyn.Model.TomlArray)files["enabled_tools"]).Count);
        Assert.Contains("inside a string", (string)files["notes"], StringComparison.Ordinal);
        Assert.Equal(Stdio.Command, files["command"]);
        Assert.Contains("# only the read tools", result, StringComparison.Ordinal);
    }

    [Fact]
    public void Vibe_Write_HeaderWithCommentAfterABlock_StaysWhole()
    {
        const string content = """
            [[mcp_servers]]
            name = "files"
            transport = "stdio"
            command = "old"
            args = [
              "a",
            ]

            [tools] # note
            command = "kept"
            """;

        var result = KnownAgents.Vibe.Format.Write(content, [Stdio], []);

        var root = Tomlyn.TomlSerializer.Deserialize<Tomlyn.Model.TomlTable>(result)!;
        Assert.Equal("kept", ((Tomlyn.Model.TomlTable)root["tools"])["command"]);
        Assert.Equal(Stdio.Command, Assert.Single(KnownAgents.Vibe.Format.Read(result)).Command);
    }

    [Fact]
    public void Codex_Write_BearerHeaderBecomesTokenEnvVar()
    {
        var result = KnownAgents.Codex.Format.Write(null, [Remote], []);

        Assert.Contains("bearer_token_env_var = \"TICKETS_TOKEN\"", result, StringComparison.Ordinal);
        Assert.Contains("http_headers = { X-Tenant = \"a1\" }", result, StringComparison.Ordinal);
    }

    [Fact]
    public void Codex_Write_RemovesServerWithSubTables()
    {
        var content = """
            [mcp_servers.files]
            command = "x"

            [mcp_servers.files.env]
            A = "1"
            """;

        var result = KnownAgents.Codex.Format.Write(content, [], ["files"]);

        Assert.Empty(KnownAgents.Codex.Format.Read(result));
    }

    [Fact]
    public void ClaudeDesktop_DoesNotSupportRemote()
    {
        Assert.False(KnownAgents.ClaudeDesktop.Format.Capabilities.Supports(Remote));
    }

    [Fact]
    public void Vibe_Write_KeepsCommentsOtherTablesAndUnmanagedKeys()
    {
        var content = """
            # my settings
            active_model = "mistral-large-4"

            [[mcp_servers]]
            name = "files"
            transport = "stdio"
            command = "old"
            startup_timeout_sec = 20

            [[mcp_servers]]
            name = "keep"
            transport = "streamable-http"
            url = "https://keep.example.com/mcp"

            [mcp_servers.auth]
            type = "static"

            [[models]]
            name = "mistral-large-4"
            """;

        var result = KnownAgents.Vibe.Format.Write(content, [Stdio], []);

        Assert.Contains("# my settings", result, StringComparison.Ordinal);
        Assert.Contains("active_model = \"mistral-large-4\"", result, StringComparison.Ordinal);
        Assert.Contains("startup_timeout_sec = 20", result, StringComparison.Ordinal);
        Assert.Contains("url = \"https://keep.example.com/mcp\"", result, StringComparison.Ordinal);
        Assert.Contains("[mcp_servers.auth]", result, StringComparison.Ordinal);
        Assert.Contains("type = \"static\"", result, StringComparison.Ordinal);
        Assert.Contains("[[models]]", result, StringComparison.Ordinal);
        Assert.DoesNotContain("\"old\"", result, StringComparison.Ordinal);
        var files = KnownAgents.Vibe.Format.Read(result).Single(s => s.Name == "files");
        Assert.Equal(Stdio.DefinitionKey(), files.DefinitionKey());
    }

    [Fact]
    public void Vibe_Write_RemovesWholeBlockIncludingAuth()
    {
        var content = """
            [[mcp_servers]]
            name = "files"
            transport = "stdio"
            command = "x"

            [mcp_servers.auth]
            type = "oauth"
            """;

        var result = KnownAgents.Vibe.Format.Write(content, [], ["files"]);

        Assert.Empty(KnownAgents.Vibe.Format.Read(result));
        Assert.DoesNotContain("auth", result, StringComparison.Ordinal);
    }

    [Fact]
    public void Vibe_Read_DetectsOauthAndRemoteTransport()
    {
        var content = """
            [[mcp_servers]]
            name = "hosted"
            transport = "streamable-http"
            url = "https://mcp.example.com/mcp"
            headers = { Authorization = "Bearer abc" }

            [mcp_servers.auth]
            type = "oauth"
            """;

        var server = Assert.Single(KnownAgents.Vibe.Format.Read(content));

        Assert.Equal(McpTransport.Http, server.Transport);
        Assert.Equal("https://mcp.example.com/mcp", server.Url);
        Assert.Equal("Bearer abc", server.Headers["Authorization"]);
        Assert.True(server.UsesOAuth);
    }

    [Fact]
    public void Vibe_Write_RemoteServer_UsesStreamableHttp()
    {
        var result = KnownAgents.Vibe.Format.Write(null, [Remote], []);

        Assert.Contains("transport = \"streamable-http\"", result, StringComparison.Ordinal);
        Assert.Contains("url = \"https://tickets.example.org/mcp\"", result, StringComparison.Ordinal);
    }

    [Fact]
    public void Vibe_Write_BearerHeader_BecomesStaticAuthWithEnvVarName()
    {
        var result = KnownAgents.Vibe.Format.Write(null, [Remote], []);

        // top-level headers must not sit next to an explicit [auth] block: the remaining
        // headers belong inside it
        Assert.Contains("[mcp_servers.auth]", result, StringComparison.Ordinal);
        Assert.True(
            result.IndexOf("[mcp_servers.auth]", StringComparison.Ordinal)
            < result.IndexOf("headers = { X-Tenant", StringComparison.Ordinal),
            "headers must come after the [auth] header");
        Assert.Contains("type = \"static\"", result, StringComparison.Ordinal);
        Assert.Contains("api_key_env = \"TICKETS_TOKEN\"", result, StringComparison.Ordinal);
        Assert.Contains("api_key_header = \"Authorization\"", result, StringComparison.Ordinal);
        Assert.Contains("api_key_format = \"Bearer {token}\"", result, StringComparison.Ordinal);
        Assert.Contains("headers = { X-Tenant = \"a1\" }", result, StringComparison.Ordinal);
        Assert.DoesNotContain("${TICKETS_TOKEN}", result, StringComparison.Ordinal);
        Assert.Equal(Remote.DefinitionKey(), Assert.Single(KnownAgents.Vibe.Format.Read(result)).DefinitionKey());
    }

    [Fact]
    public void Vibe_Write_OAuthServer_EmitsOauthAuthTableWithScopes()
    {
        var oauth = Remote with { Headers = new Dictionary<string, string>(), UsesOAuth = true };

        var result = KnownAgents.Vibe.Format.Write(null, [oauth], []);

        Assert.Contains("[mcp_servers.auth]", result, StringComparison.Ordinal);
        Assert.Contains("type = \"oauth\"", result, StringComparison.Ordinal);
        Assert.Contains("scopes = []", result, StringComparison.Ordinal);
        Assert.True(Assert.Single(KnownAgents.Vibe.Format.Read(result)).UsesOAuth);
    }

    [Fact]
    public void Vibe_Write_OAuthServerWithClient_EmitsClientIdAndRedirectPort()
    {
        var result = KnownAgents.Vibe.Format.Write(null, [TestData.OAuthServer(TestData.Client())], []);

        Assert.Contains("client_id = \"example-mcp-client\"", result, StringComparison.Ordinal);
        Assert.Contains("redirect_port = 8975", result, StringComparison.Ordinal);
        Assert.Equal(TestData.Client(), Assert.Single(KnownAgents.Vibe.Format.Read(result)).OAuthClient);
    }

    [Fact]
    public void Vibe_Write_KeepsUnmanagedAuthKeysAndReplacesTheClient()
    {
        var content = """
            [[mcp_servers]]
            name = "docs"
            transport = "streamable-http"
            url = "https://mcp.example.com/mcp"

            [mcp_servers.auth]
            type = "oauth"
            client_id = "old-client"
            resource = "https://mcp.example.com"
            """;

        var result = KnownAgents.Vibe.Format.Write(content, [TestData.OAuthServer(TestData.Client())], []);

        Assert.Contains("resource = \"https://mcp.example.com\"", result, StringComparison.Ordinal);
        Assert.Contains("client_id = \"example-mcp-client\"", result, StringComparison.Ordinal);
        Assert.DoesNotContain("old-client", result, StringComparison.Ordinal);
        Assert.Equal(TestData.Client(), Assert.Single(KnownAgents.Vibe.Format.Read(result)).OAuthClient);
    }

    [Fact]
    public void Vibe_Write_ServerWithoutAuth_DropsTheOldAuthTable()
    {
        var content = """
            [[mcp_servers]]
            name = "docs"
            transport = "streamable-http"
            url = "https://mcp.example.com/mcp"

            [mcp_servers.auth]
            type = "oauth"
            client_id = "old-client"
            """;
        var plain = TestData.OAuthServer() with { UsesOAuth = false };

        var result = KnownAgents.Vibe.Format.Write(content, [plain], []);

        Assert.DoesNotContain("auth", result, StringComparison.Ordinal);
        Assert.Null(Assert.Single(KnownAgents.Vibe.Format.Read(result)).OAuthClient);
    }

    [Fact]
    public void OpenCode_Write_RemoteServerWithClient_SetsTheOauthObject()
    {
        var result = KnownAgents.OpenCode.Format.Write(null, [TestData.OAuthServer(TestData.Client())], []);

        Assert.Contains("\"client_id\": \"example-mcp-client\"", result, StringComparison.Ordinal);
        Assert.Contains("\"callback_port\": 8975", result, StringComparison.Ordinal);
        Assert.Equal(TestData.Client(), Assert.Single(KnownAgents.OpenCode.Format.Read(result)).OAuthClient);
    }

    [Fact]
    public void OpenCode_Write_KeepsOtherOauthSettings()
    {
        var content = """
            { "mcp": { "servers": { "docs": { "type": "remote", "url": "https://mcp.example.com/mcp",
              "oauth": { "scopes": ["read"], "client_id": "old-client" } } } } }
            """;

        var result = KnownAgents.OpenCode.Format.Write(content, [TestData.OAuthServer(TestData.Client())], []);

        Assert.Contains("\"scopes\": [", result, StringComparison.Ordinal);
        Assert.Contains("\"client_id\": \"example-mcp-client\"", result, StringComparison.Ordinal);
        Assert.DoesNotContain("old-client", result, StringComparison.Ordinal);
        Assert.Equal(TestData.Client(), Assert.Single(KnownAgents.OpenCode.Format.Read(result)).OAuthClient);
    }
}
