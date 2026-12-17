using System.Text;
using AgentKeel.Core.Intake;
using AgentKeel.Core.Mcp;

namespace AgentKeel.Core.Tests.Intake;

public class RecognizerTests
{
    private static ServerDraft OnlyServer(Recognition result)
    {
        Assert.Single(result.Servers);
        return result.Servers[0];
    }

    [Fact]
    public void Recognize_McpServersJsonWithPlaceholder_AsksForSecret()
    {
        var result = Recognizer.Recognize("""
            {
              "mcpServers": {
                "files": {
                  "command": "npx",
                  "args": ["-y", "@example/files-mcp"],
                  "env": { "FILES_API_KEY": "YOUR_API_KEY_HERE" },
                }
              }
            }
            """);

        var draft = OnlyServer(result);
        Assert.Equal(SnippetKind.McpServersJson, result.Kind);
        Assert.Equal("files", draft.Server.Name);
        Assert.Equal(NameOrigin.Given, draft.NameOrigin);
        var missing = Assert.Single(draft.Missing);
        Assert.Equal(SlotKind.Env, missing.Kind);
        Assert.Equal("FILES_API_KEY", missing.Name);
        Assert.True(missing.Secret);
        Assert.False(missing.Optional);
    }

    [Fact]
    public void Recognize_RemoteEntryWithEnvColonReference_NormalisesAndOffersOptionalValue()
    {
        var result = Recognizer.Recognize("""
            {"mcpServers": {"docs": {"type": "http", "url": "https://mcp.example.com/mcp",
              "headers": {"Authorization": "Bearer ${env:DOCS_TOKEN}"}}}}
            """);

        var draft = OnlyServer(result);
        Assert.Equal(McpTransport.Http, draft.Server.Transport);
        Assert.Equal("Bearer ${DOCS_TOKEN}", draft.Server.Headers["Authorization"]);
        var missing = Assert.Single(draft.Missing);
        Assert.True(missing.Optional);
        Assert.True(missing.Secret);
        Assert.Equal("Bearer ", missing.Before);
    }

    [Fact]
    public void Recognize_VsCodeServersWithInputs_UsesInputDescription()
    {
        var result = Recognizer.Recognize("""
            {
              "servers": {
                "docs": {
                  "type": "http",
                  "url": "https://mcp.example.com/mcp",
                  "headers": { "Authorization": "Bearer ${input:docs_pat}" }
                }
              },
              "inputs": [
                { "type": "promptString", "id": "docs_pat", "description": "Docs access token", "password": true }
              ]
            }
            """);

        var missing = Assert.Single(OnlyServer(result).Missing);
        Assert.Equal(SnippetKind.VsCodeJson, result.Kind);
        Assert.Equal("Docs access token", missing.Description);
        Assert.True(missing.Secret);
        Assert.Equal("Authorization", missing.Name);
    }

    [Fact]
    public void Recognize_OpenCodeLocalEntry_SplitsCommandArray()
    {
        var result = Recognizer.Recognize("""
            {"mcp": {"files": {"type": "local", "command": ["npx", "-y", "@example/files-mcp"],
              "environment": {"FILES_TOKEN": "{env:FILES_TOKEN}"}}}}
            """);

        var draft = OnlyServer(result);
        Assert.Equal(SnippetKind.OpenCodeJson, result.Kind);
        Assert.Equal("npx", draft.Server.Command);
        Assert.Equal(["-y", "@example/files-mcp"], draft.Server.Args);
        Assert.Equal("${FILES_TOKEN}", draft.Server.Env["FILES_TOKEN"]);
    }

    [Fact]
    public void Recognize_OlderZedShape_ReadsNestedCommand()
    {
        var result = Recognizer.Recognize("""
            {"context_servers": {"notes": {"command": {"path": "npx", "args": ["-y", "@example/notes-mcp"], "env": {}}, "settings": {}}}}
            """);

        Assert.Equal(SnippetKind.ZedJson, result.Kind);
        Assert.Equal("npx", OnlyServer(result).Server.Command);
    }

    [Fact]
    public void Recognize_NameKeyedFragmentWithoutBraces_IsWrapped()
    {
        var result = Recognizer.Recognize("""
            "files": {
              "command": "npx",
              "args": ["-y", "@example/files-mcp"]
            }
            """);

        Assert.Equal("files", OnlyServer(result).Server.Name);
    }

    [Fact]
    public void Recognize_BareEntry_DerivesNameFromPackage()
    {
        var result = Recognizer.Recognize("""{ "command": "npx", "args": ["-y", "@example/files-mcp@latest"] }""");

        var draft = OnlyServer(result);
        Assert.Equal("files", draft.Server.Name);
        Assert.Equal(NameOrigin.Package, draft.NameOrigin);
    }

    [Fact]
    public void Recognize_CodexToml_ReadsTable()
    {
        var result = Recognizer.Recognize("""
            [mcp_servers.docs]
            url = "https://mcp.example.com/mcp"
            bearer_token_env_var = "DOCS_TOKEN"
            """);

        var draft = OnlyServer(result);
        Assert.Equal(SnippetKind.CodexToml, result.Kind);
        Assert.Equal("https://mcp.example.com/mcp", draft.Server.Url);
    }

    [Fact]
    public void Recognize_ClaudeMcpAddHttpWithHeaderPlaceholder_AsksForToken()
    {
        var result = Recognizer.Recognize("claude mcp add --transport http docs https://mcp.example.com/mcp --header \"Authorization: Bearer YOUR_TOKEN\"");

        var draft = OnlyServer(result);
        Assert.Equal(SnippetKind.ClaudeCommand, result.Kind);
        Assert.Equal("docs", draft.Server.Name);
        Assert.Equal("https://mcp.example.com/mcp", draft.Server.Url);
        var missing = Assert.Single(draft.Missing);
        Assert.Equal("YOUR_TOKEN", missing.Found);
        Assert.Equal("Bearer ", missing.Before);
    }

    [Fact]
    public void Recognize_ClaudeMcpAddWithClientId_KeepsPreRegisteredClient()
    {
        var draft = OnlyServer(Recognizer.Recognize("claude mcp add --transport http --client-id agent-app --callback-port 8080 docs https://mcp.example.com/mcp"));

        Assert.Equal(new OAuthClient("agent-app", 8080), draft.Server.OAuthClient);
        Assert.True(draft.Server.UsesOAuth);
    }

    [Fact]
    public void Recognize_ClaudeMcpAddStdioWithDoubleDash_KeepsCommandAndEnv()
    {
        var result = Recognizer.Recognize("claude mcp add files -e FILES_TOKEN=<your-token> -s user -- npx -y @example/files-mcp");

        var draft = OnlyServer(result);
        Assert.Equal("npx", draft.Server.Command);
        Assert.Equal(["-y", "@example/files-mcp"], draft.Server.Args);
        Assert.Equal("FILES_TOKEN", Assert.Single(draft.Missing).Name);
    }

    [Fact]
    public void Recognize_ClaudeMcpAddWithoutDoubleDash_TakesRestAsCommand()
    {
        var draft = OnlyServer(Recognizer.Recognize("claude mcp add notes npx @example/notes-mcp@latest --headless"));

        Assert.Equal("notes", draft.Server.Name);
        Assert.Equal(["@example/notes-mcp@latest", "--headless"], draft.Server.Args);
    }

    [Fact]
    public void Recognize_ClaudeAddJson_ParsesEntry()
    {
        var draft = OnlyServer(Recognizer.Recognize("""claude mcp add-json docs '{"type":"http","url":"https://mcp.example.com/mcp"}' -s user"""));

        Assert.Equal("docs", draft.Server.Name);
        Assert.Equal(McpTransport.Http, draft.Server.Transport);
    }

    [Fact]
    public void Recognize_CodexAddWithBearerEnvVar_AddsAuthorizationHeader()
    {
        var result = Recognizer.Recognize("codex mcp add docs --url https://mcp.example.com/mcp --bearer-token-env-var DOCS_TOKEN");

        var draft = OnlyServer(result);
        Assert.Equal(SnippetKind.CodexCommand, result.Kind);
        Assert.Equal("Bearer ${DOCS_TOKEN}", draft.Server.Headers["Authorization"]);
    }

    [Fact]
    public void Recognize_GeminiAddWithUrl_IsRemote()
    {
        var result = Recognizer.Recognize("gemini mcp add -t http -s user docs https://mcp.example.com/mcp");

        Assert.Equal(SnippetKind.GeminiCommand, result.Kind);
        Assert.Equal(McpTransport.Http, OnlyServer(result).Server.Transport);
    }

    [Fact]
    public void Recognize_VsCodeAddMcpCommand_ReadsNameFromJson()
    {
        var result = Recognizer.Recognize("""code --add-mcp '{"name":"files","command":"npx","args":["-y","@example/files-mcp"]}'""");

        Assert.Equal(SnippetKind.VsCodeCommand, result.Kind);
        Assert.Equal("files", OnlyServer(result).Server.Name);
    }

    [Fact]
    public void Recognize_CursorLinkWithWholeCommandLine_SplitsDockerAndAsksForToken()
    {
        const string entry = """{"command":"docker run -i --rm -e NOTES_TOKEN ghcr.io/example/notes-mcp-server","env":{"NOTES_TOKEN":"YOUR_NOTES_TOKEN"}}""";
        var config = Uri.EscapeDataString(Convert.ToBase64String(Encoding.UTF8.GetBytes(entry)));
        var result = Recognizer.Recognize($"[![Install](https://example.org/badge.svg)](cursor://anysphere.cursor-deeplink/mcp/install?name=notes&config={config})");

        var draft = OnlyServer(result);
        Assert.Equal(SnippetKind.CursorLink, result.Kind);
        Assert.Equal("notes", draft.Server.Name);
        Assert.Equal("docker", draft.Server.Command);
        Assert.Equal(["run", "-i", "--rm", "-e", "NOTES_TOKEN", "ghcr.io/example/notes-mcp-server"], draft.Server.Args);
        Assert.Equal("NOTES_TOKEN", Assert.Single(draft.Missing).Name);
    }

    [Fact]
    public void Recognize_VsCodeRedirectLinkWithInputs_UsesNameParameter()
    {
        var config = Uri.EscapeDataString("""{"type":"http","url":"https://mcp.example.com/mcp","headers":{"Authorization":"Bearer ${input:docs_pat}"}}""");
        var inputs = Uri.EscapeDataString("""[{"id":"docs_pat","type":"promptString","description":"Docs token","password":true}]""");
        var result = Recognizer.Recognize($"https://insiders.vscode.dev/redirect/mcp/install?name=docs&config={config}&inputs={inputs}");

        var draft = OnlyServer(result);
        Assert.Equal(SnippetKind.VsCodeLink, result.Kind);
        Assert.Equal("docs", draft.Server.Name);
        Assert.Equal("Docs token", Assert.Single(draft.Missing).Description);
    }

    [Fact]
    public void Recognize_VsCodeSchemeLinkInsideRedirect_DecodesWholeJson()
    {
        var inner = "vscode:mcp/install?" + Uri.EscapeDataString("""{"name":"notes","command":"npx","args":["@example/notes-mcp@latest"]}""");
        var result = Recognizer.Recognize("https://insiders.vscode.dev/redirect?url=" + Uri.EscapeDataString(inner));

        Assert.Equal("notes", OnlyServer(result).Server.Name);
    }

    [Fact]
    public void Recognize_GooseLink_ReadsRepeatedArgsAndEnvDescriptions()
    {
        var result = Recognizer.Recognize("goose://extension?cmd=npx&arg=-y&arg=%40example%2Ffiles-mcp&id=files&name=Files&env=FILES_TOKEN%3DAccess%20token");

        var draft = OnlyServer(result);
        Assert.Equal(["-y", "@example/files-mcp"], draft.Server.Args);
        var missing = Assert.Single(draft.Missing);
        Assert.Equal("Access token", missing.Description);
    }

    [Fact]
    public void Recognize_PlainNpxLine_DerivesName()
    {
        var draft = OnlyServer(Recognizer.Recognize("npx -y @modelcontextprotocol/server-files"));

        Assert.Equal("files", draft.Server.Name);
        Assert.Empty(draft.Missing);
    }

    [Fact]
    public void Recognize_DockerLineWithBareEnvName_AsksForValue()
    {
        var draft = OnlyServer(Recognizer.Recognize("docker run -i --rm -e NOTES_API_TOKEN=xxxxxxxx ghcr.io/example/notes-mcp-server:latest"));

        Assert.Equal("notes", draft.Server.Name);
        Assert.Equal(NameOrigin.Image, draft.NameOrigin);
        Assert.Contains("NOTES_API_TOKEN", draft.Server.Args);
        Assert.Equal("NOTES_API_TOKEN", Assert.Single(draft.Missing).Name);
    }

    [Fact]
    public void Recognize_McpRemoteBridge_BecomesRemoteServer()
    {
        var result = Recognizer.Recognize("""
            {"mcpServers": {"docs": {"command": "npx",
              "args": ["-y", "mcp-remote", "https://mcp.example.com/mcp", "--header", "Authorization:${AUTH_HEADER}"],
              "env": {"AUTH_HEADER": "Bearer <auth-token>"}}}}
            """);

        var draft = OnlyServer(result);
        Assert.Equal(McpTransport.Http, draft.Server.Transport);
        Assert.Equal("https://mcp.example.com/mcp", draft.Server.Url);
        Assert.Equal("<auth-token>", Assert.Single(draft.Missing).Found);
    }

    [Theory]
    [InlineData("https://mcp.example.com/mcp", McpTransport.Http)]
    [InlineData("https://mcp.example.com/sse", McpTransport.Sse)]
    [InlineData("https://git.example.com/api/mcp", McpTransport.Http)]
    public void Recognize_BareUrl_IsRemoteServerNamedAfterHost(string url, McpTransport transport)
    {
        var result = Recognizer.Recognize(url);

        var draft = OnlyServer(result);
        Assert.Equal(SnippetKind.RemoteUrl, result.Kind);
        Assert.Equal(transport, draft.Server.Transport);
        Assert.Equal("example", draft.Server.Name);
        Assert.Equal(NameOrigin.Host, draft.NameOrigin);
    }

    [Fact]
    public void Recognize_GitHubRepositoryUrl_NeedsLookup()
    {
        var result = Recognizer.Recognize("https://github.com/example/files-mcp");

        Assert.Equal(SnippetKind.Repository, result.Kind);
        Assert.Equal("example/files-mcp", result.Source?.Git?.Repository);
    }

    [Fact]
    public void Recognize_MarkdownWithFencedBlockAndContinuation_ReadsCommand()
    {
        var result = Recognizer.Recognize("""
            Add it to Claude Code:

            ```bash
            $ claude mcp add files \
                -e FILES_TOKEN=YOUR_TOKEN \
                -- npx -y @example/files-mcp
            ```
            """);

        var draft = OnlyServer(result);
        Assert.Equal("files", draft.Server.Name);
        Assert.Equal("npx", draft.Server.Command);
    }

    [Fact]
    public void Recognize_WindowsCmdWrapper_IsRemoved()
    {
        var draft = OnlyServer(Recognizer.Recognize("""{"mcpServers":{"files":{"command":"cmd","args":["/c","npx","-y","@example/files-mcp"]}}}"""));

        Assert.Equal("npx", draft.Server.Command);
        Assert.Equal(["-y", "@example/files-mcp"], draft.Server.Args);
    }

    [Fact]
    public void Recognize_AddMcpInstaller_ReadsTargetAndName()
    {
        var result = Recognizer.Recognize("npx add-mcp https://mcp.example.com/mcp -n docs -a claude-code");

        Assert.Equal(SnippetKind.InstallerCommand, result.Kind);
        Assert.Equal("docs", OnlyServer(result).Server.Name);
    }

    [Fact]
    public void Recognize_NpmPackage_NeedsLookup()
    {
        var result = Recognizer.Recognize("@example/files-mcp");

        Assert.Equal(SourceKind.NpmPackage, result.Source?.Kind);
    }

    [Fact]
    public void Recognize_RegistryName_NeedsLookup()
    {
        var result = Recognizer.Recognize("io.github.example/files-mcp");

        Assert.Equal(SourceKind.RegistryName, result.Source?.Kind);
    }

    [Fact]
    public void Recognize_ProseWithoutCommand_IsNothing()
    {
        Assert.True(Recognizer.Recognize("This server helps you manage files.").IsEmpty);
    }
}
