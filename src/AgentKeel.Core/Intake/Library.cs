using System.Text.Json;
using System.Text.Json.Nodes;
using AgentKeel.Core.Mcp;

namespace AgentKeel.Core.Intake;

public enum LibraryKind
{
    Server,
    Skill,
}

/// <summary>Where a library entry comes from.</summary>
public enum LibrarySource
{
    /// <summary>The official MCP Registry; its search matches names only.</summary>
    Registry,

    /// <summary>Docker's curated MCP catalog, searched offline after one download.</summary>
    Docker,

    /// <summary>The skills.sh directory (undocumented search endpoint).</summary>
    SkillsSh,

    /// <summary>Well-known skill repositories that ship with AgentKeel.</summary>
    Curated,
}

/// <summary>
/// One entry found in a library. Adding it goes through the usual pipeline: <see cref="ToRecognition"/> gives
/// either ready drafts or a source for <see cref="IntakeResolver.ResolveAsync"/>.
/// </summary>
public sealed record LibraryHit(LibrarySource Source, LibraryKind Kind, string Name, string Title)
{
    public string? Description { get; init; }

    public string? Category { get; init; }

    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>Installs, pulls or stars: whatever the library counts, for sorting.</summary>
    public long Popularity { get; init; }

    /// <summary>A page to read more, usually the repository.</summary>
    public string? Homepage { get; init; }

    /// <summary>Something to look up: a registry name or a git source.</summary>
    public SourceReference? Reference { get; init; }

    /// <summary>Drafts the library already describes completely (Docker catalog).</summary>
    public IReadOnlyList<ServerDraft> Drafts { get; init; } = [];

    public Recognition ToRecognition() => new()
    {
        Kind = SnippetKind.LibraryEntry,
        Servers = Drafts,
        Source = Drafts.Count > 0 ? null : Reference,
    };
}

/// <summary>Hits from every source asked, plus the sources that could not be reached.</summary>
public sealed record LibraryResult(IReadOnlyList<LibraryHit> Hits, IReadOnlyList<LibrarySource> Failed);

/// <summary>
/// The searchable library of MCP servers and skills: the MCP Registry and Docker's catalog for servers,
/// skills.sh and a short list of well-known repositories for skills. Every source is optional; one that cannot
/// be reached is reported, the others still answer.
/// </summary>
public sealed class Library(HttpClient http, string cacheDirectory)
{
    public const string DockerCatalogUrl = "https://desktop.docker.com/mcp/catalog/v3/catalog.json";
    public const string SkillsShUrl = "https://skills.sh/api/search";

    private static readonly TimeSpan CacheAge = TimeSpan.FromDays(1);

    private readonly McpRegistry _registry = new(http);
    private IReadOnlyList<LibraryHit>? _docker;

    /// <summary>Repositories with many good skills, offered for browsing without any search service.</summary>
    public static IReadOnlyList<LibraryHit> CuratedSkills { get; } =
    [
        Curated("anthropics/skills", "Anthropic", "Anthropic's example and document skills: PDF, Word, Excel, PowerPoint, design and more."),
        Curated("openai/skills", "OpenAI", "OpenAI's skill catalog for Codex."),
        Curated("vercel-labs/agent-skills", "Vercel", "Vercel's skills for React, Next.js and deployment."),
        Curated("github/awesome-copilot", "GitHub", "Community skills, instructions and agents collected by GitHub."),
        Curated("microsoft/skills", "Microsoft", "Skills that ground coding agents in Microsoft SDKs."),
        Curated("obra/superpowers", "Superpowers", "A skill set for a disciplined development workflow: planning, TDD, debugging, review."),
    ];

    /// <summary>Searches the given sources (all when none are given) in parallel.</summary>
    public async Task<LibraryResult> SearchAsync(string query, IReadOnlyCollection<LibrarySource>? sources, CancellationToken ct)
    {
        var words = Words(query);
        if (words.Count == 0)
        {
            return new LibraryResult([], []);
        }
        var asked = sources is { Count: > 0 } ? sources : Enum.GetValues<LibrarySource>();
        // Curated lists first, the registry (name matches, much noise) last.
        var tasks = asked.Distinct().OrderBy(s => s switch { LibrarySource.Docker => 0, LibrarySource.Curated => 1, LibrarySource.SkillsSh => 2, _ => 3 }).Select(source => (Source: source, Task: SearchOneAsync(source, query, words, ct))).ToList();
        var hits = new List<LibraryHit>();
        var failed = new List<LibrarySource>();
        foreach (var (source, task) in tasks)
        {
            if (await task.ConfigureAwait(false) is { } found)
            {
                hits.AddRange(found);
            }
            else
            {
                failed.Add(source);
            }
        }
        return new LibraryResult(hits, failed);
    }

    /// <summary>Everything that can be browsed without a query: Docker's catalog or the curated skill repositories.</summary>
    public async Task<LibraryResult> BrowseAsync(LibraryKind kind, CancellationToken ct)
    {
        if (kind == LibraryKind.Skill)
        {
            return new LibraryResult(CuratedSkills, []);
        }
        var docker = await DockerAsync(ct).ConfigureAwait(false);
        return docker is null
            ? new LibraryResult([], [LibrarySource.Docker])
            : new LibraryResult(docker.OrderByDescending(h => h.Popularity).ToList(), []);
    }

    private async Task<IReadOnlyList<LibraryHit>?> SearchOneAsync(LibrarySource source, string query, IReadOnlyList<string> words, CancellationToken ct)
    {
        switch (source)
        {
            case LibrarySource.Registry:
                // The registry compares names only: ask for the longest word, which is the most telling one.
                var word = words.MaxBy(w => w.Length)!;
                var servers = await _registry.SearchAsync(word, ct).ConfigureAwait(false);
                return servers.Select(s => new LibraryHit(LibrarySource.Registry, LibraryKind.Server, s.Name, s.Title ?? s.Name[(s.Name.LastIndexOf('/') + 1)..])
                {
                    Description = s.Description,
                    Homepage = s.Repository,
                    Reference = new SourceReference(SourceKind.RegistryName, s.Name),
                }).ToList();
            case LibrarySource.Docker:
                return await DockerAsync(ct).ConfigureAwait(false) is { } docker ? Rank(docker, words) : null;
            case LibrarySource.SkillsSh:
                return await SkillsShAsync(query, ct).ConfigureAwait(false);
            default:
                return Rank(CuratedSkills, words);
        }
    }

    /// <summary>Hits whose text holds every word, best matches first: name and title before tags before description.</summary>
    public static IReadOnlyList<LibraryHit> Rank(IEnumerable<LibraryHit> hits, IReadOnlyList<string> words) => hits
        .Select(h => (Hit: h, Score: Score(h, words)))
        .Where(x => x.Score > 0)
        .OrderByDescending(x => x.Score)
        .ThenByDescending(x => x.Hit.Popularity)
        .Select(x => x.Hit)
        .ToList();

    private static int Score(LibraryHit hit, IReadOnlyList<string> words)
    {
        var score = 0;
        foreach (var word in words)
        {
            var points = Contains(hit.Name, word) || Contains(hit.Title, word) ? 4
                : hit.Tags.Any(t => Contains(t, word)) || Contains(hit.Category, word) ? 2
                : Contains(hit.Description, word) ? 1
                : 0;
            if (points == 0)
            {
                return 0;
            }
            score += points;
        }
        return score;
    }

    private static bool Contains(string? text, string word) => text?.Contains(word, StringComparison.OrdinalIgnoreCase) == true;

    public static IReadOnlyList<string> Words(string query) =>
        query.Split([' ', '\t', ',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(w => w.Length >= 2).ToList();

    /// <summary>
    /// Docker's catalog, downloaded at most once a day and kept in the cache folder; the cached copy is used when
    /// the download fails.
    /// </summary>
    private async Task<IReadOnlyList<LibraryHit>?> DockerAsync(CancellationToken ct)
    {
        if (_docker is not null)
        {
            return _docker;
        }
        var file = Path.Combine(cacheDirectory, "docker-mcp-catalog.json");
        var fresh = File.Exists(file) && File.GetLastWriteTimeUtc(file) > DateTime.UtcNow - CacheAge;
        string? text = null;
        if (!fresh)
        {
            text = await GetStringAsync(DockerCatalogUrl, ct).ConfigureAwait(false);
            if (text is not null)
            {
                Directory.CreateDirectory(cacheDirectory);
                await File.WriteAllTextAsync(file, text, ct).ConfigureAwait(false);
            }
        }
        if (text is null && File.Exists(file))
        {
            text = await File.ReadAllTextAsync(file, ct).ConfigureAwait(false);
        }
        if (text is null)
        {
            return null;
        }
        try
        {
            return _docker = DockerCatalog.Parse(JsonNode.Parse(text) as JsonObject);
        }
        catch (JsonException)
        {
            File.Delete(file);
            return null;
        }
    }

    private async Task<IReadOnlyList<LibraryHit>?> SkillsShAsync(string query, CancellationToken ct)
    {
        var text = await GetStringAsync($"{SkillsShUrl}?q={Uri.EscapeDataString(query.Trim())}&limit=30", ct).ConfigureAwait(false);
        if (text is null)
        {
            return null;
        }
        try
        {
            return ParseSkillsSh(JsonNode.Parse(text) as JsonObject);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// skills.sh hits as git sources: <c>source</c> is <c>owner/repo</c> on GitHub, <c>skillId</c> the skill in it.
    /// Sources that are websites (<c>/.well-known/agent-skills</c>) are left out.
    /// </summary>
    public static IReadOnlyList<LibraryHit> ParseSkillsSh(JsonObject? root)
    {
        var hits = new List<LibraryHit>();
        foreach (var skill in (root?["skills"] as JsonArray)?.OfType<JsonObject>() ?? [])
        {
            if (Json.String(skill, "source") is not { } source || Json.String(skill, "skillId") is not { } id
                || !source.Contains('/', StringComparison.Ordinal)
                || SkillSources.Parse(source) is not { Git: { } git } reference)
            {
                continue;
            }
            hits.Add(new LibraryHit(LibrarySource.SkillsSh, LibraryKind.Skill, id, Json.String(skill, "name") ?? id)
            {
                Description = source,
                Popularity = (skill["installs"] as JsonValue)?.TryGetValue<long>(out var installs) == true ? installs : 0,
                Homepage = git.WebUrl,
                Reference = reference with { Only = [id], SkillsOnly = true },
            });
        }
        return hits;
    }

    private static LibraryHit Curated(string repository, string title, string description) =>
        new(LibrarySource.Curated, LibraryKind.Skill, repository, title)
        {
            Description = description,
            Homepage = "https://github.com/" + repository,
            Reference = SkillSources.Parse(repository)! with { SkillsOnly = true },
        };

    private async Task<string?> GetStringAsync(string url, CancellationToken ct)
    {
        try
        {
            using var response = await http.GetAsync(new Uri(url), ct).ConfigureAwait(false);
            return response.IsSuccessStatusCode ? await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false) : null;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            return null;
        }
    }
}
