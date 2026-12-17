using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using AgentKeel.Core.Intake;
using AgentKeel.Core.Mcp;

namespace AgentKeel.Core.Tests.Intake;

public sealed class LibraryTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("agentkeel-library-");
    private readonly StubHandler _web = new();
    private readonly HttpClient _http;

    public LibraryTests() => _http = new HttpClient(_web);

    private string Cache => Path.Combine(_root.FullName, "cache");

    public void Dispose()
    {
        _http.Dispose();
        _web.Dispose();
        _root.Delete(recursive: true);
    }

    private const string DockerCatalog = """
        {"version": 3, "registry": {
          "notes": {"title": "Notes", "type": "server", "description": "Keeps notes in a local database.",
            "image": "mcp/notes@sha256:abc", "upstream": "https://github.com/example/notes-mcp",
            "secrets": [{"name": "notes.api_key", "env": "NOTES_API_KEY", "description": "See [the docs](https://example.com/key)"}],
            "env": [{"name": "NOTES_MODE", "value": "stdio"}, {"name": "NOTES_URL", "value": "{{notes.url}}"}, {"name": "NOTES_LEVEL", "value": "{{notes.level}}"}],
            "volumes": ["{{notes.data_path}}:/data"],
            "command": ["--transport=stdio"],
            "config": [{"name": "notes", "properties": [
              {"Name": "url", "Schema": {"type": "string", "description": "Address of the notes service"}},
              {"Name": "level", "Schema": {"type": "string", "description": "Log level"}},
              {"Name": "data_path", "Schema": {"type": "string", "description": "Folder for the database"}}],
              "required": ["url", "data_path"]}],
            "metadata": {"category": "productivity", "tags": ["notes", "markdown"], "pulls": 500}},
          "docs": {"title": "Docs Search", "type": "remote", "description": "Searches library documentation.",
            "remote": {"transport_type": "streamable-http", "url": "https://mcp.example.com/mcp", "headers": {"Authorization": "Bearer ${DOCS_TOKEN}"}},
            "secrets": [{"name": "docs.token", "env": "DOCS_TOKEN"}],
            "metadata": {"category": "documentation", "tags": ["docs"], "pulls": 9000}},
          "old": {"title": "Old Notes (Archived)", "type": "server", "image": "mcp/old", "metadata": {}},
          "shell": {"title": "Shell", "type": "poci", "metadata": {}}
        }}
        """;

    [Fact]
    public void DockerParse_ImageEntry_BuildsDockerRunWithSecretsAndRequiredSettings()
    {
        var hit = DockerHits().Single(h => h.Name == "notes");

        var draft = Assert.Single(hit.Drafts);
        Assert.Equal("docker", draft.Server.Command);
        Assert.Equal(["run", "-i", "--rm", "-e", "NOTES_API_KEY", "-e", "NOTES_MODE", "-e", "NOTES_URL", "-v", "<data_path>:/data", "mcp/notes", "--transport=stdio"],
            draft.Server.Args);
        Assert.False(draft.Server.Env.ContainsKey("NOTES_LEVEL"));
        var key = draft.Missing.Single(m => m.Name == "NOTES_API_KEY");
        Assert.True(key.Secret);
        Assert.Equal("See the docs (https://example.com/key)", key.Description);
        Assert.Equal("Address of the notes service", draft.Missing.Single(m => m.Name == "NOTES_URL").Description);
        Assert.Contains(draft.Missing, m => m.Kind == SlotKind.Argument && m.Description == "Folder for the database");
        Assert.Equal("https://github.com/example/notes-mcp", hit.Homepage);
    }

    [Fact]
    public void DockerParse_RemoteEntry_AsksForTheHeaderSecret()
    {
        var draft = Assert.Single(DockerHits().Single(h => h.Name == "docs").Drafts);

        Assert.Equal(McpTransport.Http, draft.Server.Transport);
        var token = Assert.Single(draft.Missing);
        Assert.Equal(SlotKind.Header, token.Kind);
        Assert.True(token.Secret);
        Assert.False(token.Optional);
        Assert.Equal("Bearer ", token.Before);
    }

    [Fact]
    public void DockerParse_ArchivedAndToolOnlyEntries_AreLeftOut()
    {
        Assert.Equal(["notes", "docs"], DockerHits().Select(h => h.Name));
    }

    [Fact]
    public void Rank_SeveralWords_NeedsAllAndPrefersTitleOverDescription()
    {
        var hits = DockerHits();

        Assert.Equal(["notes"], Library.Rank(hits, ["notes", "markdown"]).Select(h => h.Name));
        Assert.Equal(["docs", "notes"], Library.Rank(hits, ["d"]).Select(h => h.Name).Take(2));
        Assert.Empty(Library.Rank(hits, ["notes", "weather"]));
    }

    [Fact]
    public void ParseSkillsSh_GitHubSources_BecomeGitSourcesWithTheSkillPreselected()
    {
        var root = JsonNode.Parse("""
            {"skills": [
              {"id": "example/skills/pdf", "source": "example/skills", "skillId": "pdf", "name": "pdf", "installs": 1200},
              {"id": "docs.example.com/guide", "source": "docs.example.com", "skillId": "guide", "name": "guide", "installs": 5}
            ]}
            """) as JsonObject;

        var hit = Assert.Single(Library.ParseSkillsSh(root));

        Assert.Equal(1200, hit.Popularity);
        Assert.Equal(SourceKind.Git, hit.Reference!.Kind);
        Assert.Equal("example/skills", hit.Reference.Git!.Repository);
        Assert.Equal(["pdf"], hit.Reference.Only);
        Assert.True(hit.Reference.SkillsOnly);
    }

    [Fact]
    public async Task Search_AllSources_CollectsHitsAndReportsUnreachableOnes()
    {
        _web.Json(Library.DockerCatalogUrl, DockerCatalog);
        _web.Json("https://registry.modelcontextprotocol.io/v0.1/servers?search=notes&version=latest&limit=30",
            """{"servers": [{"server": {"name": "io.github.example/notes", "description": "Notes over MCP"}}]}""");
        var library = new Library(_http, Cache);

        var result = await library.SearchAsync("notes", null, CancellationToken.None);

        Assert.Equal([LibrarySource.SkillsSh], result.Failed);
        Assert.Contains(result.Hits, h => h.Source == LibrarySource.Registry && h.Reference?.Value == "io.github.example/notes");
        Assert.Contains(result.Hits, h => h.Source == LibrarySource.Docker && h.Name == "notes");
    }

    [Fact]
    public async Task Browse_Servers_UsesTheCachedCatalogWhenOffline()
    {
        _web.Json(Library.DockerCatalogUrl, DockerCatalog);
        await new Library(_http, Cache).BrowseAsync(LibraryKind.Server, CancellationToken.None);
        File.SetLastWriteTimeUtc(Path.Combine(Cache, "docker-mcp-catalog.json"), DateTime.UtcNow.AddDays(-3));
        _web.Clear();

        var result = await new Library(_http, Cache).BrowseAsync(LibraryKind.Server, CancellationToken.None);

        Assert.Empty(result.Failed);
        Assert.Equal(["docs", "notes"], result.Hits.Select(h => h.Name));
    }

    [Fact]
    public void ToRecognition_DockerHit_CarriesDraftsAndSkillHitCarriesSource()
    {
        var docker = DockerHits()[0].ToRecognition();
        var curated = Library.CuratedSkills[0].ToRecognition();

        Assert.Single(docker.Servers);
        Assert.Null(docker.Source);
        Assert.Equal(SourceKind.Git, curated.Source?.Kind);
        Assert.True(curated.Source!.SkillsOnly);
    }

    private static IReadOnlyList<LibraryHit> DockerHits() => Core.Intake.DockerCatalog.Parse(JsonNode.Parse(DockerCatalog) as JsonObject);

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Dictionary<string, string> _responses = new(StringComparer.Ordinal);

        public void Json(string url, string body) => _responses[url] = body;

        public void Clear() => _responses.Clear();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(_responses.TryGetValue(request.RequestUri!.AbsoluteUri, out var body)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
