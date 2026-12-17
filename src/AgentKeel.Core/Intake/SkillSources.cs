using System.Text.RegularExpressions;

namespace AgentKeel.Core.Intake;

/// <summary>
/// A repository on a git host, and optionally a ref and a folder in it. When a URL does not say where the
/// ref ends and the path starts (<c>tree/feature/x/skills/pdf</c>), <see cref="RefAndPath"/> keeps both and
/// the resolver splits them using the repository's ref list.
/// </summary>
public sealed record GitLocation(string Host, string Repository)
{
    public string? Ref { get; init; }

    public string? Path { get; init; }

    /// <summary>Unsplit <c>&lt;ref&gt;/&lt;path&gt;</c> from a tree or blob URL.</summary>
    public string? RefAndPath { get; init; }

    public string WebUrl => $"https://{Host}/{Repository}";

    public string GitUrl => $"https://{Host}/{Repository}.git";

    public bool IsGitHub => Host == "github.com";

    public bool IsGitLab => Host == "gitlab.com" || Host.StartsWith("gitlab.", StringComparison.Ordinal);

    public override string ToString() =>
        Repository + (Ref is null && RefAndPath is null ? string.Empty : "@" + (RefAndPath ?? Ref)) + (Path is null ? string.Empty : ":" + Path);
}

/// <summary>
/// Where skills come from: <c>npx skills add</c>, <c>gh skill install</c>, <c>/plugin marketplace add</c> plus
/// <c>/plugin install</c>, <c>amp skill add</c>, <c>gemini skills install</c>, git host URLs and
/// <c>owner/repo[@skill][#ref]</c> shorthands.
/// </summary>
public static partial class SkillSources
{
    /// <summary>Skill install commands, possibly over two lines (marketplace add, then plugin install).</summary>
    internal static Recognition? FromCommands(IReadOnlyList<string> lines)
    {
        SourceReference? source = null;
        string? plugin = null;
        foreach (var line in lines)
        {
            var words = ShellWords.Split(line);
            var found = Command(words, out var pluginName);
            plugin ??= pluginName;
            source ??= found;
        }
        if (source is null && plugin is null)
        {
            return null;
        }
        if (source is null)
        {
            return null; // "/plugin install x@market" alone does not say where the marketplace lives
        }
        return new Recognition
        {
            Kind = SnippetKind.SkillCommand,
            Source = source with { Plugin = plugin ?? source.Plugin, SkillsOnly = true },
        };
    }

    private static SourceReference? Command(List<string> words, out string? plugin)
    {
        plugin = null;
        if (words.Count < 2)
        {
            return null;
        }
        var rest = words.SkipWhile(w => w is "npx" or "pnpm" or "bunx" or "dlx" or "-y" or "--yes").ToList();
        if (rest is ["skills" or "skills@latest", "add", var target, ..])
        {
            var only = Values(rest, "--skill", "-s");
            return Parse(target) is { } source ? source with { Only = [.. source.Only, .. only] } : null;
        }
        if (words is ["gh", "skill", "install", var repo, ..])
        {
            var skill = words.Skip(4).FirstOrDefault(w => !w.StartsWith('-'));
            string? version = null;
            if (skill?.IndexOf('@', StringComparison.Ordinal) is > 0 and var at)
            {
                version = skill[(at + 1)..];
                skill = skill[..at];
            }
            version = Values(words, "--pin").FirstOrDefault() ?? version;
            if (Parse(repo) is not { Git: { } git } source)
            {
                return null;
            }
            return source with
            {
                Git = git with { Ref = version ?? git.Ref },
                Only = skill is null ? source.Only : [skill],
            };
        }
        if (words is ["claude", "plugin", ..])
        {
            words = ["/plugin", .. words.Skip(2)];
        }
        if (words is ["/plugin", "marketplace", "add", var market, ..])
        {
            return Parse(market);
        }
        if (words is ["/plugin", "install", var id, ..])
        {
            plugin = id.Split('@')[0];
            return Values(words, "--marketplace").FirstOrDefault() is { } marketplace ? Parse(marketplace) : null;
        }
        if (words is ["amp", "skill", "add", var ampSource, ..])
        {
            return Parse(ampSource);
        }
        if (words is ["gemini", "skills", "install", var url, ..])
        {
            var path = Values(words, "--path").FirstOrDefault();
            return Parse(url) is { Git: { } git } source && path is not null ? source with { Git = git with { Path = path.Trim('/') } } : Parse(url);
        }
        return null;
    }

    /// <summary>
    /// A git URL, a tree/blob/raw URL, <c>git@host:owner/repo.git</c> or the GitHub shorthand
    /// <c>owner/repo[/path][@skill-or-ref][#ref]</c>.
    /// </summary>
    public static SourceReference? Parse(string text)
    {
        var value = text.Trim();
        if (SshUrl().Match(value) is { Success: true } ssh)
        {
            return Git(new GitLocation(ssh.Groups["host"].Value, Trim(ssh.Groups["repo"].Value)));
        }
        if (Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http")
        {
            return FromUrl(uri, value);
        }
        if (Shorthand().Match(value) is { Success: true } m)
        {
            var location = new GitLocation("github.com", $"{m.Groups["owner"].Value}/{Trim(m.Groups["repo"].Value)}")
            {
                Path = m.Groups["path"].Success ? m.Groups["path"].Value.Trim('/') : null,
                Ref = m.Groups["ref"].Success ? m.Groups["ref"].Value : null,
            };
            var only = new List<string>();
            if (m.Groups["at"].Success)
            {
                var at = m.Groups["at"].Value;
                if (VersionOrSha().IsMatch(at))
                {
                    location = location with { Ref = at };
                }
                else
                {
                    only.Add(at);
                }
            }
            return Git(location) with { Only = only };
        }
        return null;
    }

    private static SourceReference? FromUrl(Uri uri, string value)
    {
        var host = uri.Host.ToLowerInvariant();
        var segments = uri.AbsolutePath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.UnescapeDataString).ToArray();
        if (host == "raw.githubusercontent.com" && segments.Length >= 4)
        {
            return Git(new GitLocation("github.com", $"{segments[0]}/{segments[1]}")
            {
                RefAndPath = string.Join('/', segments[2..^1]),
            }) with { SkillsOnly = true };
        }
        if (value.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) || value.EndsWith(".skill", StringComparison.OrdinalIgnoreCase)
            || value.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase) || value.EndsWith(".tgz", StringComparison.OrdinalIgnoreCase)
            || segments.Length > 0 && segments[^1].Equals("SKILL.md", StringComparison.OrdinalIgnoreCase) && host != "github.com")
        {
            return new SourceReference(SourceKind.ArchiveUrl, value) { SkillsOnly = true };
        }

        // GitLab: /group/sub/project/-/tree/<ref>/<path>
        var dash = Array.IndexOf(segments, "-");
        if (dash >= 2)
        {
            var location = new GitLocation(host, Trim(string.Join('/', segments[..dash])));
            if (segments.Length > dash + 2 && segments[dash + 1] is "tree" or "blob" or "raw")
            {
                location = location with { RefAndPath = SkillFolder(segments[(dash + 2)..]) };
            }
            return Git(location);
        }
        if (segments.Length < 2)
        {
            return null;
        }
        var repo = new GitLocation(host, $"{segments[0]}/{Trim(segments[1])}");
        if (segments.Length == 2)
        {
            return Git(repo);
        }
        // GitHub: tree|blob/<ref>/<path>; Forgejo/Gitea: src/branch|tag|commit/<ref>/<path>
        if (segments[2] is "tree" or "blob" && segments.Length > 3)
        {
            return Git(repo with { RefAndPath = SkillFolder(segments[3..]) });
        }
        if (segments[2] == "src" && segments.Length > 4 && segments[3] is "branch" or "tag" or "commit")
        {
            return Git(repo with { RefAndPath = SkillFolder(segments[4..]) });
        }
        return host == "github.com" ? Git(repo) : null;
    }

    /// <summary>A path to <c>SKILL.md</c> means the folder that holds it.</summary>
    private static string SkillFolder(string[] parts) =>
        string.Join('/', parts.Length > 1 && parts[^1].Equals("SKILL.md", StringComparison.OrdinalIgnoreCase) ? parts[..^1] : parts);

    private static SourceReference Git(GitLocation location) => new(SourceKind.Git, location.WebUrl) { Git = location };

    private static string Trim(string repo) => repo.EndsWith(".git", StringComparison.Ordinal) ? repo[..^4] : repo;

    private static List<string> Values(List<string> words, params string[] names)
    {
        var result = new List<string>();
        for (var i = 0; i < words.Count; i++)
        {
            foreach (var name in names)
            {
                if (words[i] == name && i + 1 < words.Count)
                {
                    result.Add(words[i + 1]);
                }
                else if (words[i].StartsWith(name + "=", StringComparison.Ordinal))
                {
                    result.Add(words[i][(name.Length + 1)..]);
                }
            }
        }
        return result;
    }

    [GeneratedRegex(@"^git@(?<host>[\w.-]+):(?<repo>[\w.-]+/[\w./-]+?)(\.git)?$")]
    private static partial Regex SshUrl();

    [GeneratedRegex(@"^(github:)?(?<owner>[A-Za-z0-9][\w.-]*)/(?<repo>[\w.-]+)(?<path>(/[\w.-]+)+)?(@(?<at>[\w.^~-]+))?(#(?<ref>[\w./-]+))?$")]
    private static partial Regex Shorthand();

    [GeneratedRegex(@"^(v?\d+(\.\d+){0,2}([-+][\w.]+)?|[0-9a-f]{40})$")]
    private static partial Regex VersionOrSha();
}
