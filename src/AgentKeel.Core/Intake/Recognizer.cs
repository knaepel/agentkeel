using System.Text.RegularExpressions;
using AgentKeel.Core.Mcp;

namespace AgentKeel.Core.Intake;

/// <summary>
/// Recognises whatever people paste from a README or a website: configuration snippets of every client,
/// install links, CLI commands, launch lines, remote URLs, packages, repositories and skill sources.
/// Pure and offline; anything that needs a lookup comes back as a <see cref="SourceReference"/>.
/// </summary>
public static partial class Recognizer
{
    public static Recognition Recognize(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return Recognition.None;
        }
        var whole = text.Trim();
        if (whole.StartsWith("---", StringComparison.Ordinal) && SkillHeader().IsMatch(whole))
        {
            return new Recognition { Kind = SnippetKind.SkillText, Source = new SourceReference(SourceKind.SkillText, whole) { SkillsOnly = true } };
        }

        foreach (var block in PastedText.Blocks(text))
        {
            if (Block(block) is { IsEmpty: false } result)
            {
                return result;
            }
        }
        return Recognition.None;
    }

    private static Recognition? Block(string block)
    {
        if (JsonSnippets.Recognize(block) is { } json)
        {
            return json;
        }
        if (block.Contains("[mcp_servers", StringComparison.Ordinal) && Toml(block) is { } toml)
        {
            return toml;
        }
        var single = block.Trim();
        if (!single.Any(char.IsWhiteSpace))
        {
            return InstallLinks.Recognize(single) ?? Word(single);
        }
        if (InstallLinks.Recognize(block) is { } link)
        {
            return link;
        }
        return CommandLines.Recognize(block);
    }

    /// <summary>A single word: a URL, a local path, a package or an <c>owner/repo</c> shorthand.</summary>
    private static Recognition? Word(string word)
    {
        if (CommandLines.IsUrl(word))
        {
            if (SkillSources.Parse(word) is { } source
                && (source.Git is { } git && (KnownGitHost(git.Host) || git.RefAndPath is not null || word.EndsWith(".git", StringComparison.Ordinal))
                    || source.Kind == SourceKind.ArchiveUrl || source.SkillsOnly))
            {
                return new Recognition { Kind = source.SkillsOnly ? SnippetKind.SkillSource : SnippetKind.Repository, Source = source };
            }
            var server = new McpServer
            {
                Name = string.Empty,
                Transport = Uri.TryCreate(word, UriKind.Absolute, out var uri) && uri.AbsolutePath.TrimEnd('/').EndsWith("/sse", StringComparison.OrdinalIgnoreCase)
                    ? McpTransport.Sse
                    : McpTransport.Http,
                Url = word,
            };
            return new Recognition { Kind = SnippetKind.RemoteUrl, Servers = [Drafts.Create(server)] };
        }
        if (LocalPath().IsMatch(word))
        {
            return new Recognition { Kind = SnippetKind.SkillSource, Source = new SourceReference(SourceKind.LocalPath, word) { SkillsOnly = true } };
        }
        if (NpmPackage().IsMatch(word))
        {
            return new Recognition { Kind = SnippetKind.Package, Source = new SourceReference(SourceKind.NpmPackage, word) };
        }
        if (word.StartsWith("pypi:", StringComparison.OrdinalIgnoreCase))
        {
            return new Recognition { Kind = SnippetKind.Package, Source = new SourceReference(SourceKind.PyPiPackage, word[5..]) };
        }
        if (RegistryName().IsMatch(word))
        {
            return new Recognition { Kind = SnippetKind.RegistryEntry, Source = new SourceReference(SourceKind.RegistryName, word) };
        }
        if (SkillSources.Parse(word) is { } shorthand)
        {
            return new Recognition { Kind = shorthand.Only.Count > 0 ? SnippetKind.SkillSource : SnippetKind.Repository, Source = shorthand };
        }
        return null;
    }

    private static Recognition? Toml(string block)
    {
        try
        {
            var servers = new CodexFormat().Read(block);
            var drafts = servers.Select(s => Drafts.Create(CommandLines.Tidy(s), NameOrigin.Given)).ToList();
            return drafts.Count == 0 ? null : new Recognition { Kind = SnippetKind.CodexToml, Servers = drafts };
        }
        catch (McpConfigException)
        {
            return null;
        }
    }

    private static bool KnownGitHost(string host) =>
        host is "github.com" or "gitlab.com" or "codeberg.org" or "bitbucket.org";

    [GeneratedRegex(@"^---\s*\n(.*\n)*?name:\s*\S", RegexOptions.Multiline)]
    private static partial Regex SkillHeader();

    [GeneratedRegex(@"^(~|\.{1,2})?[/\\]|^[A-Za-z]:[/\\]")]
    private static partial Regex LocalPath();

    [GeneratedRegex(@"^@[a-z0-9][\w.-]*/[\w.-]+(@[\w.^~-]+)?$")]
    private static partial Regex NpmPackage();

    /// <summary>Reverse-DNS registry names such as <c>io.github.owner/repo</c>.</summary>
    [GeneratedRegex(@"^[a-z][a-z0-9-]*(\.[a-z0-9-]+)+/[\w.-]+$")]
    private static partial Regex RegistryName();
}
