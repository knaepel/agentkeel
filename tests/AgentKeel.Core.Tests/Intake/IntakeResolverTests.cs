using System.Formats.Tar;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using AgentKeel.Core.Intake;
using AgentKeel.Core.Mcp;

namespace AgentKeel.Core.Tests.Intake;

public sealed class IntakeResolverTests : IDisposable
{
    private const string Commit = "0123456789abcdef0123456789abcdef01234567";
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("agentkeel-intake-");
    private readonly StubHandler _web = new();
    private readonly HttpClient _http;

    public IntakeResolverTests() => _http = new HttpClient(_web);

    private string Work => Path.Combine(_root.FullName, "work");

    public void Dispose()
    {
        _http.Dispose();
        _web.Dispose();
        _root.Delete(recursive: true);
    }

    [Fact]
    public void ParseAdvertisement_PktLines_ReadsRefsAndHead()
    {
        var (refs, head) = GitArchive.ParseAdvertisement(Advertisement(("refs/heads/main", Commit), ("refs/tags/v1.0", Commit)));

        Assert.Equal("refs/heads/main", head);
        Assert.Equal(Commit, refs["refs/heads/main"]);
        Assert.Equal(Commit, refs["refs/tags/v1.0"]);
    }

    [Fact]
    public async Task Resolve_GitHubRepository_ListsSkillsAndSkipsTemplate()
    {
        ServeRepository(("skills/pdf/SKILL.md", TestData.SkillFile("pdf", "Works with PDF files.")),
            ("skills/pdf/scripts/fill.py", "print('fill')"),
            ("template/SKILL.md", TestData.SkillFile("template-skill")),
            ("README.md", "# Skills"));
        var resolver = new IntakeResolver(_http, Work);

        var resolution = await resolver.ResolveAsync(Recognizer.Recognize("npx skills add example/skills --skill pdf").Source!, new Dictionary<string, string>(), CancellationToken.None);

        var skills = resolution.Skills!.Skills;
        Assert.Equal(["pdf", "template-skill"], skills.Select(s => s.Name));
        Assert.True(skills[0].Preselected);
        Assert.NotNull(skills[1].Problem);
        Assert.Equal(Commit, resolution.Skills.Origin?.Commit);
        Assert.Equal("main", resolution.Skills.Origin?.Ref);
    }

    [Fact]
    public async Task Resolve_TreeUrlWithSlashInBranch_SplitsRefFromPath()
    {
        ServeRepository([("skills/pdf/SKILL.md", TestData.SkillFile("pdf"))], branch: "feature/new");
        var resolver = new IntakeResolver(_http, Work);
        var source = Recognizer.Recognize("https://github.com/example/skills/tree/feature/new/skills/pdf").Source!;

        var resolution = await resolver.ResolveAsync(source, new Dictionary<string, string>(), CancellationToken.None);

        var skill = Assert.Single(resolution.Skills!.Skills);
        Assert.Equal("skills/pdf", skill.RelativePath);
        Assert.Equal("feature/new", resolution.Skills.Origin?.Ref);
    }

    [Fact]
    public async Task Install_SkillFromRepository_RecordsOriginAndDetectsUpdate()
    {
        ServeRepository(("skills/pdf/SKILL.md", TestData.SkillFile("pdf")));
        var resolver = new IntakeResolver(_http, Work);
        var resolution = await resolver.ResolveAsync(Recognizer.Recognize("example/skills").Source!, new Dictionary<string, string>(), CancellationToken.None);
        var skillsDir = Path.Combine(_root.FullName, "catalog", "skills");

        var folder = SkillImport.Install(resolution.Skills!.Skills[0], skillsDir, "common", resolution.Skills.Origin, Path.Combine(_root.FullName, "backup"));

        var origin = SkillImport.ReadOrigin(folder);
        Assert.Equal("skills/pdf", origin?.Path);
        Assert.Equal(SkillImport.Hash(folder), origin?.Hash);

        const string newer = "fedcba9876543210fedcba9876543210fedcba98";
        _web.Clear();
        ServeRepository([("skills/pdf/SKILL.md", TestData.SkillFile("pdf", "Works with PDF files, now better."))], commit: newer);
        var updates = await resolver.CheckUpdatesAsync([("pdf", "common", folder)], CancellationToken.None);

        var update = Assert.Single(updates);
        Assert.Equal(SkillUpdateState.Changed, update.State);
        Assert.Equal(["~ SKILL.md"], update.Changes);

        SkillImport.Replace(folder, update.Incoming!, update.NewOrigin!, Path.Combine(_root.FullName, "backup2"));
        Assert.Contains("now better", File.ReadAllText(Path.Combine(folder, "SKILL.md")), StringComparison.Ordinal);
        Assert.Equal(newer, SkillImport.ReadOrigin(folder)?.Commit);
    }

    [Fact]
    public async Task Resolve_PluginInstall_LimitsToPluginSkills()
    {
        const string marketplace = """
            {"name": "example-plugins", "owner": {"name": "Example"},
             "plugins": [{"name": "documents", "source": "./", "skills": ["./skills/pdf"]},
                         {"name": "other", "source": "./", "skills": ["./skills/slides"]}]}
            """;
        ServeRepository(("skills/pdf/SKILL.md", TestData.SkillFile("pdf")), ("skills/slides/SKILL.md", TestData.SkillFile("slides")),
            (".claude-plugin/marketplace.json", marketplace));
        var source = Recognizer.Recognize("/plugin marketplace add example/skills\n/plugin install documents@example-plugins").Source!;

        var resolution = await new IntakeResolver(_http, Work).ResolveAsync(source, new Dictionary<string, string>(), CancellationToken.None);

        var skill = Assert.Single(resolution.Skills!.Skills);
        Assert.Equal("pdf", skill.Name);
        Assert.True(skill.Preselected);
    }

    [Fact]
    public async Task Resolve_McpServerRepository_ReadsReadmeSnippets()
    {
        ServeRepository(("README.md", """
            # Files MCP

            ```json
            {"mcpServers": {"files": {"command": "npx", "args": ["-y", "@example/files-mcp"], "env": {"FILES_TOKEN": "<token>"}}}}
            ```
            """));

        var resolution = await new IntakeResolver(_http, Work).ResolveAsync(Recognizer.Recognize("https://github.com/example/skills").Source!, new Dictionary<string, string>(), CancellationToken.None);

        var draft = Assert.Single(resolution.Servers);
        Assert.Equal("files", draft.Server.Name);
        Assert.Single(draft.Missing);
    }

    [Fact]
    public async Task Resolve_SkillText_UsesNameFromFrontMatter()
    {
        var source = Recognizer.Recognize(TestData.SkillFile("release-notes")).Source!;

        var resolution = await new IntakeResolver(_http, Work).ResolveAsync(source, new Dictionary<string, string> { ["release-notes"] = "private" }, CancellationToken.None);

        var skill = Assert.Single(resolution.Skills!.Skills);
        Assert.Equal("release-notes", skill.Name);
        Assert.Equal("private", skill.ExistingScope);
        Assert.False(skill.Preselected);
    }

    [Fact]
    public async Task Enrich_NpxPackageInRegistry_AddsRequiredSecretWithDescription()
    {
        _web.Json("https://registry.npmjs.org/@example%2Ffiles-mcp/latest", """{"name":"@example/files-mcp","mcpName":"io.github.example/files-mcp"}""");
        _web.Json("https://registry.modelcontextprotocol.io/v0.1/servers/io.github.example%2Ffiles-mcp/versions/latest", """
            {"server": {"name": "io.github.example/files-mcp", "packages": [{"registryType": "npm", "identifier": "@example/files-mcp",
              "environmentVariables": [{"name": "FILES_TOKEN", "description": "Token for the files API", "isRequired": true, "isSecret": true}]}]}}
            """);
        var draft = Recognizer.Recognize("npx -y @example/files-mcp").Servers[0];

        var enriched = await new McpRegistry(_http).EnrichAsync(draft, CancellationToken.None);

        var missing = Assert.Single(enriched.Missing);
        Assert.Equal("FILES_TOKEN", missing.Name);
        Assert.Equal("Token for the files API", missing.Description);
        Assert.True(missing.Secret);
    }

    [Fact]
    public void ToDrafts_ServerJsonWithPackageAndRemote_OffersBoth()
    {
        var json = (JsonObject)JsonNode.Parse("""
            {"name": "io.github.example/notes-mcp",
             "packages": [{"registryType": "oci", "identifier": "ghcr.io/example/notes-mcp:1.0",
               "environmentVariables": [{"name": "NOTES_TOKEN", "isRequired": true, "isSecret": true}]}],
             "remotes": [{"type": "streamable-http", "url": "https://mcp.example.com/notes",
               "headers": [{"name": "Authorization", "value": "Bearer {notes_token}", "isRequired": true, "isSecret": true, "description": "Notes token"}]}]}
            """)!;

        var drafts = McpRegistry.ToDrafts(json);

        Assert.Equal(2, drafts.Count);
        Assert.Equal(["run", "-i", "--rm", "-e", "NOTES_TOKEN", "ghcr.io/example/notes-mcp:1.0"], drafts[0].Server.Args);
        Assert.Equal("notes", drafts[0].Server.Name);
        Assert.Equal(McpTransport.Http, drafts[1].Server.Transport);
        var header = Assert.Single(drafts[1].Missing);
        Assert.Equal("Bearer ", header.Before);
        Assert.Equal("Notes token", header.Description);
    }

    [Fact]
    public async Task ExtractTarGz_EntryOutsideTarget_IsSkipped()
    {
        var archive = TarGz(("repo/ok.txt", "fine"), ("repo/../../evil.txt", "bad"));
        var target = Path.Combine(_root.FullName, "extract");

        await GitArchive.ExtractTarGzAsync(new MemoryStream(archive), target, CancellationToken.None);

        Assert.True(File.Exists(Path.Combine(target, "repo", "ok.txt")));
        Assert.False(File.Exists(Path.Combine(_root.FullName, "evil.txt")));
    }

    private void ServeRepository(params (string Path, string Content)[] files) => ServeRepository(files, "main", Commit);

    private void ServeRepository((string Path, string Content)[] files, string branch = "main", string commit = Commit)
    {
        _web.Bytes("https://github.com/example/skills.git/info/refs?service=git-upload-pack", Advertisement(("refs/heads/" + branch, commit)));
        _web.Bytes($"https://codeload.github.com/example/skills/tar.gz/{commit}", TarGz(files.Select(f => ("skills-" + commit[..7] + "/" + f.Path, f.Content)).ToArray()));
    }

    private static byte[] Advertisement(params (string Ref, string Sha)[] refs)
    {
        var b = new StringBuilder();
        void Line(string text) => b.Append((text.Length + 4).ToString("x4", System.Globalization.CultureInfo.InvariantCulture)).Append(text);
        Line("# service=git-upload-pack\n");
        b.Append("0000");
        Line($"{refs[0].Sha} HEAD\0multi_ack symref=HEAD:{refs[0].Ref} agent=git/2\n");
        foreach (var (reference, sha) in refs)
        {
            Line($"{sha} {reference}\n");
        }
        b.Append("0000");
        return Encoding.UTF8.GetBytes(b.ToString());
    }

    private static byte[] TarGz(params (string Path, string Content)[] files)
    {
        var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Fastest, leaveOpen: true))
        using (var writer = new TarWriter(gzip, TarEntryFormat.Pax))
        {
            foreach (var (path, content) in files)
            {
                writer.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, path) { DataStream = new MemoryStream(Encoding.UTF8.GetBytes(content)) });
            }
        }
        return output.ToArray();
    }

    /// <summary>Answers fixed URLs; everything else is a 404.</summary>
    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Dictionary<string, byte[]> _responses = new(StringComparer.Ordinal);

        public void Bytes(string url, byte[] body) => _responses[url] = body;

        public void Json(string url, string body) => _responses[url] = Encoding.UTF8.GetBytes(body);

        public void Clear() => _responses.Clear();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(_responses.TryGetValue(request.RequestUri!.AbsoluteUri, out var body)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
