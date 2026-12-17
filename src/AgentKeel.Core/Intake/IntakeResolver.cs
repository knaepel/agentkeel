using AgentKeel.Core.Mcp;

namespace AgentKeel.Core.Intake;

/// <summary>What a looked-up source holds: server drafts, skills, or both (a repository can have both).</summary>
public sealed record Resolution
{
    public IReadOnlyList<ServerDraft> Servers { get; init; } = [];

    public SkillSet? Skills { get; init; }

    /// <summary>Set when the source could be fetched but nothing usable was found in it.</summary>
    public string? Message { get; init; }

    public bool IsEmpty => Servers.Count == 0 && (Skills is null || Skills.Skills.Count == 0);
}

/// <summary>The update state of one catalog skill that remembers its source.</summary>
public enum SkillUpdateState
{
    UpToDate,
    Changed,
    LocallyModified,
    Failed,
}

public sealed record SkillUpdate(string Name, string Scope, string Folder, SkillOrigin Origin, SkillUpdateState State)
{
    public SkillOrigin? NewOrigin { get; init; }

    /// <summary>The upstream copy, ready to replace the catalog folder.</summary>
    public string? Incoming { get; init; }

    public IReadOnlyList<string> Changes { get; init; } = [];

    public string? Message { get; init; }
}

/// <summary>
/// Fetches what <see cref="Recognizer"/> could not decide offline: packages and registry entries, git
/// repositories (skills, <c>server.json</c>, README snippets), archives, local folders and pasted SKILL.md text.
/// </summary>
public sealed class IntakeResolver
{
    private readonly HttpClient http;
    private readonly string workRoot;
    private readonly McpRegistry _registry;

    /// <param name="workRoot">Folder for downloads; copies older than a day are removed here.</param>
    public IntakeResolver(HttpClient http, string workRoot)
    {
        this.http = http;
        this.workRoot = workRoot;
        _registry = new McpRegistry(http);
        RemoveOldDownloads(workRoot);
    }

    private static void RemoveOldDownloads(string root)
    {
        if (!Directory.Exists(root))
        {
            return;
        }
        foreach (var folder in Directory.EnumerateDirectories(root))
        {
            try
            {
                if (Directory.GetLastWriteTimeUtc(folder) < DateTime.UtcNow.AddDays(-1))
                {
                    Directory.Delete(folder, recursive: true);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // still in use or not ours to remove; try again next time
            }
        }
    }

    public McpRegistry Registry => _registry;

    /// <summary>A client with a generic user agent and a sensible timeout.</summary>
    public static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("AgentKeel/" + (typeof(IntakeResolver).Assembly.GetName().Version?.ToString(3) ?? "0"));
        return client;
    }

    /// <param name="existingSkills">Skill name → scope of what the catalog already has.</param>
    public async Task<Resolution> ResolveAsync(SourceReference source, IReadOnlyDictionary<string, string> existingSkills, CancellationToken ct)
    {
        switch (source.Kind)
        {
            case SourceKind.RegistryName:
                return FromRegistry(await _registry.GetAsync(source.Value, ct).ConfigureAwait(false), source.Value);
            case SourceKind.NpmPackage:
                return await PackageAsync(source.Value, await _registry.NpmNameAsync(source.Value, ct).ConfigureAwait(false), "npx", ct).ConfigureAwait(false);
            case SourceKind.PyPiPackage:
                return await PackageAsync(source.Value, await _registry.PyPiNameAsync(source.Value, ct).ConfigureAwait(false), "uvx", ct).ConfigureAwait(false);
            case SourceKind.Git when source.Git is { } location:
                return await GitAsync(location, source, existingSkills, ct).ConfigureAwait(false);
            case SourceKind.ArchiveUrl:
            {
                var work = NewWorkDirectory();
                var root = await GitArchive.DownloadArchiveAsync(source.Value, work, http, ct).ConfigureAwait(false);
                return Skills(root, null, source, null, existingSkills, work);
            }
            case SourceKind.LocalPath:
                return Local(source, existingSkills);
            case SourceKind.SkillText:
            {
                var work = NewWorkDirectory();
                return Skills(SkillImport.FromText(source.Value, work), null, source, null, existingSkills, work);
            }
            default:
                return new Resolution { Message = "Nothing to look up." };
        }
    }

    /// <summary>Checks every catalog skill that remembers its source for upstream changes. One download per repository commit.</summary>
    public async Task<IReadOnlyList<SkillUpdate>> CheckUpdatesAsync(IEnumerable<(string Name, string Scope, string Folder)> skills, CancellationToken ct)
    {
        var results = new List<SkillUpdate>();
        var downloads = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, scope, folder) in skills)
        {
            if (SkillImport.ReadOrigin(folder) is not { } origin)
            {
                continue;
            }
            try
            {
                if (SkillSources.Parse(origin.Repository)?.Git is not { } location)
                {
                    results.Add(new SkillUpdate(name, scope, folder, origin, SkillUpdateState.Failed) { Message = "unknown repository" });
                    continue;
                }
                var resolved = await GitArchive.ResolveAsync(location with { Ref = origin.Ref, Path = null, RefAndPath = null }, http, ct).ConfigureAwait(false);
                var locallyModified = origin.Hash is not null && SkillImport.Hash(folder) != origin.Hash;
                if (resolved.Commit == origin.Commit)
                {
                    results.Add(new SkillUpdate(name, scope, folder, origin, locallyModified ? SkillUpdateState.LocallyModified : SkillUpdateState.UpToDate));
                    continue;
                }
                var key = location.Repository + "@" + resolved.Commit;
                if (!downloads.TryGetValue(key, out var root))
                {
                    root = await GitArchive.DownloadAsync(resolved, NewWorkDirectory(), http, ct).ConfigureAwait(false);
                    downloads[key] = root;
                }
                var incoming = origin.Path is null ? root : Path.Combine(root, origin.Path.Replace('/', Path.DirectorySeparatorChar));
                var newOrigin = origin with { Commit = resolved.Commit };
                if (!Directory.Exists(incoming))
                {
                    results.Add(new SkillUpdate(name, scope, folder, origin, SkillUpdateState.Failed) { Message = $"'{origin.Path}' no longer exists upstream" });
                    continue;
                }
                var changes = SkillImport.Diff(folder, incoming);
                var state = changes.Count == 0 ? SkillUpdateState.UpToDate : locallyModified ? SkillUpdateState.LocallyModified : SkillUpdateState.Changed;
                results.Add(new SkillUpdate(name, scope, folder, origin, state) { NewOrigin = newOrigin, Incoming = incoming, Changes = changes });
            }
            catch (Exception e) when (e is InvalidOperationException or HttpRequestException or IOException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                results.Add(new SkillUpdate(name, scope, folder, origin, SkillUpdateState.Failed) { Message = e.Message });
            }
        }
        return results;
    }

    private async Task<Resolution> PackageAsync(string package, string? registryName, string launcher, CancellationToken ct)
    {
        if (registryName is not null && await _registry.GetAsync(registryName, ct).ConfigureAwait(false) is { } json)
        {
            var fromRegistry = FromRegistry(json, registryName);
            if (fromRegistry.Servers.Count > 0)
            {
                return fromRegistry;
            }
        }
        var args = launcher == "npx" ? new List<string> { "-y", package } : [package];
        return new Resolution { Servers = [Drafts.Create(new McpServer { Name = string.Empty, Command = launcher, Args = args })] };
    }

    private static Resolution FromRegistry(System.Text.Json.Nodes.JsonObject? json, string name) => json is null
        ? new Resolution { Message = $"'{name}' is not in the MCP Registry." }
        : new Resolution { Servers = McpRegistry.ToDrafts(json) };

    private async Task<Resolution> GitAsync(GitLocation location, SourceReference source, IReadOnlyDictionary<string, string> existingSkills, CancellationToken ct)
    {
        var resolved = await GitArchive.ResolveAsync(location, http, ct).ConfigureAwait(false);
        var work = NewWorkDirectory();
        var root = await GitArchive.DownloadAsync(resolved, work, http, ct).ConfigureAwait(false);
        var origin = new SkillOrigin(location.WebUrl, null, resolved.Ref, resolved.Commit);

        var servers = new List<ServerDraft>();
        if (!source.SkillsOnly && resolved.Path is null)
        {
            servers.AddRange(await RepositoryServersAsync(root, ct).ConfigureAwait(false));
        }
        var skills = Skills(root, resolved.Path, source, origin, existingSkills, work);
        return skills with { Servers = servers, Message = skills.IsEmpty && servers.Count == 0 ? "No skills and no MCP server setup found in the repository." : null };
    }

    /// <summary>
    /// A repository that is an MCP server: its <c>server.json</c> (the registry copy when published there),
    /// else the install snippets in its README.
    /// </summary>
    private async Task<IReadOnlyList<ServerDraft>> RepositoryServersAsync(string root, CancellationToken ct)
    {
        var serverJson = Path.Combine(root, "server.json");
        if (File.Exists(serverJson) && JsonSnippets.Parse(await File.ReadAllTextAsync(serverJson, ct).ConfigureAwait(false)) is { } local)
        {
            var name = Mcp.Json.String(local, "name");
            var json = name is null ? null : await _registry.GetAsync(name, ct).ConfigureAwait(false);
            var drafts = McpRegistry.ToDrafts(json ?? local);
            if (drafts.Count > 0 && drafts.All(d => !d.Server.Args.Any(a => a.Contains("${", StringComparison.Ordinal))))
            {
                return drafts;
            }
        }

        var readme = Directory.EnumerateFiles(root).FirstOrDefault(f => Path.GetFileName(f).StartsWith("README", StringComparison.OrdinalIgnoreCase));
        if (readme is null)
        {
            return [];
        }
        var text = await File.ReadAllTextAsync(readme, ct).ConfigureAwait(false);
        var found = new List<ServerDraft>();
        var results = PastedText.Fenced(text).Select(Recognizer.Recognize).Append(InstallLinks.Recognize(text) ?? Recognition.None);
        foreach (var result in results)
        {
            foreach (var draft in result.Servers)
            {
                if (found.All(f => f.Server.DefinitionKey() != draft.Server.DefinitionKey()))
                {
                    found.Add(draft);
                }
            }
            if (found.Count >= 6)
            {
                break;
            }
        }
        return found;
    }

    private Resolution Local(SourceReference source, IReadOnlyDictionary<string, string> existingSkills)
    {
        var path = source.Value.StartsWith('~')
            ? Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile), source.Value[1..].TrimStart('/', '\\'))
            : Path.GetFullPath(source.Value);
        if (Directory.Exists(path))
        {
            return Skills(path, null, source, null, existingSkills, null);
        }
        if (!File.Exists(path))
        {
            return new Resolution { Message = $"{path} does not exist." };
        }
        if (Path.GetFileName(path).Equals("SKILL.md", StringComparison.OrdinalIgnoreCase))
        {
            return Skills(Path.GetDirectoryName(path)!, null, source, null, existingSkills, null);
        }
        var work = NewWorkDirectory();
        using (var stream = File.OpenRead(path))
        {
            GitArchive.ExtractZip(stream, work);
        }
        return Skills(work, null, source, null, existingSkills, work);
    }

    private static Resolution Skills(string root, string? path, SourceReference source, SkillOrigin? origin, IReadOnlyDictionary<string, string> existing, string? work)
    {
        var candidates = SkillImport.Find(root, path, source.Only, source.Plugin, existing);
        return new Resolution { Skills = new SkillSet(candidates, origin, work) };
    }

    private string NewWorkDirectory()
    {
        var folder = Path.Combine(workRoot, Guid.NewGuid().ToString("N")[..12]);
        Directory.CreateDirectory(folder);
        return folder;
    }
}
