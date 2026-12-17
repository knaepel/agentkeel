using AgentKeel.Core.Mcp;

namespace AgentKeel.Core.Intake;

/// <summary>What a pasted text turned out to be.</summary>
public enum SnippetKind
{
    Unknown,
    McpServersJson,
    VsCodeJson,
    OpenCodeJson,
    ZedJson,
    ServerEntryJson,
    CodexToml,
    ClaudeCommand,
    CodexCommand,
    GeminiCommand,
    OpenCodeCommand,
    VsCodeCommand,
    OtherMcpAddCommand,
    InstallerCommand,
    CursorLink,
    VsCodeLink,
    VisualStudioLink,
    LmStudioLink,
    KiroLink,
    GooseLink,
    CommandLine,
    RemoteUrl,
    Package,
    RegistryEntry,
    Repository,
    SkillCommand,
    SkillSource,
    SkillText,
    LibraryEntry,
}

/// <summary>Where a value that still has to be filled in sits in a server definition.</summary>
public enum SlotKind
{
    Env,
    Header,
    Argument,
    Url,
}

/// <summary>Where the suggested server name came from, so the form can say so.</summary>
public enum NameOrigin
{
    Given,
    Package,
    Image,
    Host,
    Command,
}

/// <summary>
/// A value the pasted snippet left open: a placeholder such as <c>YOUR_API_KEY</c>, an empty secret, or a
/// <c>${VAR}</c> reference. The filled value is <see cref="Before"/> + input + <see cref="After"/>.
/// </summary>
public sealed record MissingValue
{
    public required SlotKind Kind { get; init; }

    /// <summary>Env name, header name, or a readable name for an argument or the URL. Also the vault name.</summary>
    public required string Name { get; init; }

    /// <summary>Position in <see cref="McpServer.Args"/> for <see cref="SlotKind.Argument"/>.</summary>
    public int Index { get; init; } = -1;

    /// <summary>The placeholder or reference exactly as pasted.</summary>
    public required string Found { get; init; }

    public bool Secret { get; init; }

    /// <summary>A <c>${VAR}</c> reference: leaving it empty keeps reading the variable from the environment.</summary>
    public bool Optional { get; init; }

    public string? Description { get; init; }

    public string Before { get; init; } = string.Empty;

    public string After { get; init; } = string.Empty;

    /// <summary>The name used for the vault reference <c>vault:&lt;server&gt;/&lt;name&gt;</c>.</summary>
    public string VaultName => Kind switch
    {
        SlotKind.Header => "HEADER_" + Name.ToUpperInvariant().Replace('-', '_'),
        SlotKind.Url => "URL",
        _ => Name,
    };
}

/// <summary>One server found in the pasted text, ready for the form.</summary>
public sealed record ServerDraft(McpServer Server, IReadOnlyList<MissingValue> Missing, NameOrigin NameOrigin)
{
    /// <summary>Short notes on what was translated, e.g. "mcp-remote bridge turned into a remote server".</summary>
    public IReadOnlyList<string> Notes { get; init; } = [];
}

/// <summary>The outcome of recognising a pasted text. Either it holds drafts, or it names a source to fetch.</summary>
public sealed record Recognition
{
    public static Recognition None { get; } = new() { Kind = SnippetKind.Unknown };

    public required SnippetKind Kind { get; init; }

    public IReadOnlyList<ServerDraft> Servers { get; init; } = [];

    /// <summary>Something that has to be looked up online first: a package, a registry entry, a repository, a skill source.</summary>
    public SourceReference? Source { get; init; }

    public bool IsEmpty => Servers.Count == 0 && Source is null;

    /// <summary>English label for the CLI; the app has its own translations.</summary>
    public string Label => Describe(Kind);

    public static string Describe(SnippetKind kind) => kind switch
    {
        SnippetKind.McpServersJson => "mcpServers JSON",
        SnippetKind.VsCodeJson => "VS Code mcp.json",
        SnippetKind.OpenCodeJson => "OpenCode configuration",
        SnippetKind.ZedJson => "Zed context_servers",
        SnippetKind.ServerEntryJson => "server entry (JSON)",
        SnippetKind.CodexToml => "Codex config.toml",
        SnippetKind.ClaudeCommand => "claude mcp add",
        SnippetKind.CodexCommand => "codex mcp add",
        SnippetKind.GeminiCommand => "gemini mcp add",
        SnippetKind.OpenCodeCommand => "opencode mcp add",
        SnippetKind.VsCodeCommand => "code --add-mcp",
        SnippetKind.OtherMcpAddCommand => "mcp add command",
        SnippetKind.InstallerCommand => "installer command",
        SnippetKind.CursorLink => "Cursor install link",
        SnippetKind.VsCodeLink => "VS Code install link",
        SnippetKind.VisualStudioLink => "Visual Studio install link",
        SnippetKind.LmStudioLink => "LM Studio install link",
        SnippetKind.KiroLink => "Kiro install link",
        SnippetKind.GooseLink => "Goose install link",
        SnippetKind.CommandLine => "command line",
        SnippetKind.RemoteUrl => "remote URL",
        SnippetKind.Package => "package",
        SnippetKind.RegistryEntry => "MCP Registry entry",
        SnippetKind.Repository => "repository",
        SnippetKind.SkillCommand => "skill install command",
        SnippetKind.SkillSource => "skill source",
        SnippetKind.SkillText => "SKILL.md",
        SnippetKind.LibraryEntry => "library entry",
        _ => "unknown",
    };
}

public enum SourceKind
{
    NpmPackage,
    PyPiPackage,
    RegistryName,
    Git,
    ArchiveUrl,
    LocalPath,
    SkillText,
}

/// <summary>A source AgentKeel has to fetch or open before it can show drafts or skills.</summary>
public sealed record SourceReference(SourceKind Kind, string Value)
{
    /// <summary>For <see cref="SourceKind.Git"/>: host, repository, ref and path.</summary>
    public GitLocation? Git { get; init; }

    /// <summary>Skills to preselect (from <c>--skill</c>, <c>owner/repo@skill</c> or a plugin).</summary>
    public IReadOnlyList<string> Only { get; init; } = [];

    /// <summary>A Claude Code plugin to take the skills of, from <c>/plugin install name@marketplace</c>.</summary>
    public string? Plugin { get; init; }

    /// <summary>True when the source is clearly about skills (a skill command or a SKILL.md path).</summary>
    public bool SkillsOnly { get; init; }
}
