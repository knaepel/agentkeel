namespace AgentKeel.Core.Skills;

/// <summary>Finds repositories and worktrees below a workspace and the <c>info/exclude</c> file git reads for them.</summary>
public static class GitRepositories
{
    /// <summary>Folders never searched for repositories: dependencies, build output, virtual environments.</summary>
    public static IReadOnlySet<string> SkippedFolders { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "node_modules", "bin", "obj", "vendor", ".venv", "venv", "__pycache__", "dist", "build", "target",
    };

    /// <summary>How many folder levels below a workspace are searched for repositories.</summary>
    public const int MaxDepth = 4;

    /// <summary>
    /// Every folder below <paramref name="root"/> (including itself) that has a <c>.git</c> folder or file, at
    /// most <see cref="MaxDepth"/> levels down. Does not descend into repositories, hidden or skipped folders,
    /// or linked folders.
    /// </summary>
    /// <remarks>
    /// The depth limit keeps a workspace that is a whole drive (a network share, a synced cloud folder) from
    /// being walked folder by folder, which takes minutes on a network mount.
    /// </remarks>
    public static IReadOnlyList<string> Find(string root)
    {
        var result = new List<string>();
        if (Directory.Exists(root))
        {
            Walk(Path.GetFullPath(root), 0, result);
        }
        return result;
    }

    public static bool IsRepository(string folder)
    {
        var git = Path.Combine(folder, ".git");
        return Directory.Exists(git) || File.Exists(git);
    }

    private static void Walk(string folder, int depth, List<string> result)
    {
        if (IsRepository(folder))
        {
            result.Add(folder);
            return;
        }
        if (depth >= MaxDepth)
        {
            return;
        }
        IEnumerable<DirectoryInfo> children;
        try
        {
            children = new DirectoryInfo(folder).EnumerateDirectories().OrderBy(d => d.Name, StringComparer.Ordinal).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return;
        }
        foreach (var child in children)
        {
            if (child.Name.StartsWith('.') || SkippedFolders.Contains(child.Name) || child.LinkTarget is not null)
            {
                continue;
            }
            Walk(child.FullName, depth + 1, result);
        }
    }

    /// <summary>
    /// The git directory of a repository: <c>.git</c> itself, or for a worktree or submodule the folder named
    /// by the <c>gitdir:</c> line of the <c>.git</c> file.
    /// </summary>
    public static string? GitDirectory(string repository)
    {
        var git = Path.Combine(repository, ".git");
        if (Directory.Exists(git))
        {
            return Path.GetFullPath(git);
        }
        if (!File.Exists(git))
        {
            return null;
        }
        var line = File.ReadLines(git).FirstOrDefault(l => l.StartsWith("gitdir:", StringComparison.Ordinal));
        return line is null ? null : Path.GetFullPath(line["gitdir:".Length..].Trim(), repository);
    }

    /// <summary>
    /// The shared git directory: worktrees keep a <c>commondir</c> file that points back to the main
    /// repository's git directory, where <c>info/exclude</c> lives for all of its worktrees.
    /// </summary>
    public static string? CommonDirectory(string repository)
    {
        var gitDir = GitDirectory(repository);
        if (gitDir is null)
        {
            return null;
        }
        var commonFile = Path.Combine(gitDir, "commondir");
        if (!File.Exists(commonFile))
        {
            return gitDir;
        }
        var common = File.ReadAllText(commonFile).Trim();
        return common.Length == 0 ? gitDir : Path.GetFullPath(common, gitDir);
    }

    public static string? ExcludeFile(string repository) =>
        CommonDirectory(repository) is { } common ? Path.Combine(common, "info", "exclude") : null;
}
