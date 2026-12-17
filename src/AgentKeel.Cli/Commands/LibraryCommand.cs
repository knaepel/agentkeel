using AgentKeel.Core;
using AgentKeel.Core.Intake;

namespace AgentKeel.Cli;

/// <summary>
/// <c>keel library servers|skills [--category &lt;name&gt;]</c>: browse what can be added without knowing a name.
/// Searching and adding goes through <c>keel add --search</c>.
/// </summary>
internal static class LibraryCommand
{
    public const string Usage =
        "Usage: keel library servers [--category <name>]   Docker's curated MCP catalog\n" +
        "       keel library skills                        well-known skill repositories\n" +
        "       keel library categories                    the server categories\n" +
        "Add an entry with: keel add --source docker --search <name>, or keel add <owner/repo> for a skill repository.";

    public static int Run(string[] args)
    {
        var service = KeelService.Current();
        using var http = IntakeResolver.CreateHttpClient();
        var library = new Library(http, service.Env.Combine(service.Paths.StateDirectory, "library"));
        var category = args.SkipWhile(a => a != "--category").Skip(1).FirstOrDefault();

        switch (args.FirstOrDefault())
        {
            case "servers" or "categories":
                var result = library.BrowseAsync(LibraryKind.Server, CancellationToken.None).GetAwaiter().GetResult();
                if (result.Failed.Count > 0)
                {
                    Console.Error.WriteLine($"keel: {Label(LibrarySource.Docker)} could not be reached and is not cached yet.");
                    return 1;
                }
                if (args[0] == "categories")
                {
                    foreach (var group in result.Hits.GroupBy(h => h.Category ?? "other").OrderBy(g => g.Key, StringComparer.Ordinal))
                    {
                        Console.WriteLine($"{group.Count(),4}  {group.Key}");
                    }
                    return 0;
                }
                var hits = result.Hits.Where(h => category is null || string.Equals(h.Category, category, StringComparison.OrdinalIgnoreCase)).ToList();
                Print(hits);
                return hits.Count == 0 ? 1 : 0;
            case "skills":
                Print(library.BrowseAsync(LibraryKind.Skill, CancellationToken.None).GetAwaiter().GetResult().Hits);
                return 0;
            default:
                Console.Error.WriteLine(Usage);
                return 2;
        }
    }

    public static void Print(IReadOnlyList<LibraryHit> hits)
    {
        for (var i = 0; i < hits.Count; i++)
        {
            var hit = hits[i];
            var description = hit.Description is { Length: > 90 } d ? d[..89] + "…" : hit.Description;
            var popularity = hit.Popularity > 0 ? $"  ({Count(hit.Popularity)} {(hit.Source == LibrarySource.Docker ? "pulls" : "installs")})" : string.Empty;
            Console.WriteLine($"{i + 1,3}  [{Short(hit.Source)}] {hit.Name}  {description}{popularity}");
        }
    }

    public static LibrarySource ParseSource(string text) => text.ToLowerInvariant() switch
    {
        "registry" or "mcp" => LibrarySource.Registry,
        "docker" => LibrarySource.Docker,
        "skills" or "skills.sh" => LibrarySource.SkillsSh,
        "curated" => LibrarySource.Curated,
        _ => throw new InvalidOperationException($"unknown source '{text}'; use registry, docker, skills or curated."),
    };

    public static string Label(LibrarySource source) => source switch
    {
        LibrarySource.Registry => "the MCP Registry",
        LibrarySource.Docker => "Docker's MCP catalog",
        LibrarySource.SkillsSh => "skills.sh",
        _ => "the curated skill list",
    };

    private static string Short(LibrarySource source) => source switch
    {
        LibrarySource.Registry => "registry",
        LibrarySource.Docker => "docker",
        LibrarySource.SkillsSh => "skills",
        _ => "curated",
    };

    private static string Count(long n) => n switch
    {
        >= 1_000_000 => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{n / 1_000_000.0:0.#}M"),
        >= 1_000 => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{n / 1_000.0:0.#}k"),
        _ => n.ToString(System.Globalization.CultureInfo.InvariantCulture),
    };
}
