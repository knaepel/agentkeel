using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using AgentKeel.Core.Mcp;
using AgentKeel.Core.Skills;

namespace AgentKeel.Core.Intake;

/// <summary>Where a catalog skill came from, kept next to it in <c>.keel-source.toml</c> for updates.</summary>
public sealed record SkillOrigin(string Repository, string? Path, string Ref, string Commit)
{
    /// <summary>SHA-256 of the skill folder as it was taken over, so local edits can be told from upstream ones.</summary>
    public string? Hash { get; init; }

    public string Describe() => $"{Repository}{(Path is null ? string.Empty : "/" + Path)} @ {Ref} ({Commit[..Math.Min(7, Commit.Length)]})";
}

/// <summary>A skill found in a source, with what the user should know before taking it over.</summary>
public sealed record SkillCandidate(string Name, string? Description, string? License, string Folder, string RelativePath)
{
    /// <summary>Why it cannot be taken over as it is (invalid front matter, a template), or null.</summary>
    public string? Problem { get; init; }

    /// <summary>The scope that already has a skill of this name, or null.</summary>
    public string? ExistingScope { get; init; }

    /// <summary>Asked for by the pasted command (<c>--skill</c>, <c>@skill</c>, a plugin).</summary>
    public bool Preselected { get; init; }

    public bool CanTake => Problem is null;
}

/// <summary>Skills found in one fetched or local source.</summary>
public sealed record SkillSet(IReadOnlyList<SkillCandidate> Skills, SkillOrigin? Origin, string? WorkDirectory)
{
    /// <summary>Removes the downloaded copy.</summary>
    public void Clean()
    {
        if (WorkDirectory is not null && Directory.Exists(WorkDirectory))
        {
            Directory.Delete(WorkDirectory, recursive: true);
        }
    }
}

/// <summary>Finds skills in a folder tree, takes them into the catalog and records where they came from.</summary>
public static class SkillImport
{
    public const string SourceFile = ".keel-source.toml";

    private static readonly HashSet<string> SkippedFolders = [".git", "node_modules", "__pycache__", ".venv", "dist", "build"];

    /// <summary>
    /// Every <c>SKILL.md</c> below <paramref name="root"/> (a folder that has one is not searched further),
    /// limited to <paramref name="path"/> and, for a plugin, to the skills its marketplace entry lists.
    /// </summary>
    public static IReadOnlyList<SkillCandidate> Find(
        string root, string? path, IReadOnlyCollection<string> only, string? plugin, IReadOnlyDictionary<string, string> existing)
    {
        var start = path is null ? root : Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));
        if (!Directory.Exists(start))
        {
            throw new InvalidOperationException($"'{path}' does not exist in the source.");
        }
        var pluginPaths = plugin is null ? null : PluginSkills(root, plugin);
        var found = new List<SkillCandidate>();
        Walk(start, root, 0, found, existing);

        if (pluginPaths is not null)
        {
            found = found.Where(c => pluginPaths.Any(p => c.RelativePath == p || c.RelativePath.StartsWith(p + "/", StringComparison.Ordinal))).ToList();
        }
        var preselectAll = found.Count == 1 || pluginPaths is not null;
        return found
            .Select(c => c with { Preselected = c.CanTake && c.ExistingScope is null && (preselectAll || only.Contains(c.Name)) })
            .OrderBy(c => c.Problem is not null)
            .ThenBy(c => c.Name, StringComparer.Ordinal)
            .ToList();
    }

    private static void Walk(string folder, string root, int depth, List<SkillCandidate> found, IReadOnlyDictionary<string, string> existing)
    {
        var file = Directory.EnumerateFiles(folder).FirstOrDefault(f => Path.GetFileName(f).Equals(SkillCatalog.SkillFile, StringComparison.OrdinalIgnoreCase));
        if (file is not null)
        {
            found.Add(Candidate(folder, root, file, existing));
            return;
        }
        if (depth >= 6)
        {
            return;
        }
        foreach (var child in Directory.EnumerateDirectories(folder).Order(StringComparer.Ordinal))
        {
            if (!SkippedFolders.Contains(Path.GetFileName(child)) && (File.GetAttributes(child) & FileAttributes.ReparsePoint) == 0)
            {
                Walk(child, root, depth + 1, found, existing);
            }
        }
    }

    private static SkillCandidate Candidate(string folder, string root, string file, IReadOnlyDictionary<string, string> existing)
    {
        var content = File.ReadAllText(file);
        var folderName = Path.GetFileName(folder);
        var (frontmatter, _) = SkillFrontmatter.Parse(content);
        var name = frontmatter?.Name ?? folderName;
        var relative = Path.GetRelativePath(root, folder).Replace('\\', '/');
        if (relative == ".")
        {
            relative = string.Empty;
            folderName = name; // a skill at the root of its source takes its own name
        }
        var problems = SkillFrontmatter.Validate(content, folderName);
        var problem = problems.Count > 0 ? string.Join("; ", problems) : null;
        if (problem is null && !SkillEditor.IsValidName(name))
        {
            problem = "the name may only hold lower case letters, digits and single hyphens";
        }
        return new SkillCandidate(name, frontmatter?.Description, frontmatter?.Values.GetValueOrDefault("license"), folder, relative)
        {
            Problem = problem,
            ExistingScope = existing.GetValueOrDefault(name),
        };
    }

    /// <summary>The skill folders a Claude Code plugin brings, from <c>.claude-plugin/marketplace.json</c>.</summary>
    private static List<string>? PluginSkills(string root, string plugin)
    {
        var file = Path.Combine(root, ".claude-plugin", "marketplace.json");
        if (!File.Exists(file) || JsonSnippets.Parse(File.ReadAllText(file)) is not { } marketplace)
        {
            return null;
        }
        var entry = (marketplace["plugins"] as JsonArray)?.OfType<JsonObject>().FirstOrDefault(p => Json.String(p, "name") == plugin);
        if (entry is null)
        {
            throw new InvalidOperationException($"The marketplace has no plugin '{plugin}'.");
        }
        var source = Json.String(entry, "source")?.TrimStart('.', '/') ?? string.Empty;
        var skills = Json.Strings(entry, "skills").Select(s => Combine(source, s.TrimStart('.', '/'))).ToList();
        return skills.Count > 0 ? skills : [Combine(source, "skills")];

        static string Combine(string a, string b) => string.Join('/', new[] { a, b }.Where(p => p.Length > 0)).Trim('/');
    }

    /// <summary>
    /// Copies a skill into <c>skills/&lt;scope&gt;/&lt;name&gt;</c>. An existing skill of the same name (in any scope)
    /// is moved to <paramref name="backupDirectory"/> first.
    /// </summary>
    public static string Install(SkillCandidate skill, string skillsDirectory, string scope, SkillOrigin? origin, string backupDirectory)
    {
        if (!skill.CanTake)
        {
            throw new InvalidOperationException($"{skill.Name}: {skill.Problem}");
        }
        if (skill.ExistingScope is { } existingScope)
        {
            var existing = Path.Combine(skillsDirectory, existingScope, skill.Name);
            if (Directory.Exists(existing))
            {
                Directory.CreateDirectory(backupDirectory);
                var stem = Path.Combine(backupDirectory, $"{existingScope}-{skill.Name}");
                var backup = stem;
                for (var n = 2; Directory.Exists(backup); n++)
                {
                    backup = $"{stem}.{n}";
                }
                Skills.SkillEditor.MoveDirectory(existing, backup);
            }
        }
        var target = Path.Combine(skillsDirectory, scope, skill.Name);
        CopyFolder(skill.Folder, target);
        if (origin is not null)
        {
            WriteOrigin(target, origin with { Path = string.IsNullOrEmpty(skill.RelativePath) ? null : skill.RelativePath, Hash = Hash(target) });
        }
        return target;
    }

    /// <summary>A SKILL.md pasted as text, written into a work folder named after it.</summary>
    public static string FromText(string text, string workDirectory)
    {
        var (frontmatter, _) = SkillFrontmatter.Parse(text);
        var name = frontmatter?.Name is { Length: > 0 } n ? n : "new-skill";
        var folder = Path.Combine(workDirectory, ServerNames.Clean(name));
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, SkillCatalog.SkillFile), text.ReplaceLineEndings("\n").TrimEnd() + "\n");
        return workDirectory;
    }

    public static SkillOrigin? ReadOrigin(string skillFolder)
    {
        var file = Path.Combine(skillFolder, SourceFile);
        if (!File.Exists(file))
        {
            return null;
        }
        try
        {
            var table = Toml.Parse(File.ReadAllText(file));
            return Toml.Text(table, "repository") is { } repository && Toml.Text(table, "commit") is { } commit
                ? new SkillOrigin(repository, Toml.Text(table, "path"), Toml.Text(table, "ref") ?? "HEAD", commit) { Hash = Toml.Text(table, "hash") }
                : null;
        }
        catch (McpConfigException)
        {
            return null;
        }
    }

    public static void WriteOrigin(string skillFolder, SkillOrigin origin)
    {
        var b = new StringBuilder();
        b.Append("# Where AgentKeel took this skill from; used by 'keel skills update'.\n");
        b.Append("repository = ").Append(Toml.String(origin.Repository)).Append('\n');
        if (origin.Path is not null)
        {
            b.Append("path = ").Append(Toml.String(origin.Path)).Append('\n');
        }
        b.Append("ref = ").Append(Toml.String(origin.Ref)).Append('\n');
        b.Append("commit = ").Append(Toml.String(origin.Commit)).Append('\n');
        if (origin.Hash is not null)
        {
            b.Append("hash = ").Append(Toml.String(origin.Hash)).Append('\n');
        }
        File.WriteAllText(Path.Combine(skillFolder, SourceFile), b.ToString());
    }

    /// <summary>SHA-256 over every file's relative path and bytes, in a fixed order, without the source file.</summary>
    public static string Hash(string folder)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var file in Files(folder))
        {
            sha.AppendData(Encoding.UTF8.GetBytes(file.Relative + "\0"));
            sha.AppendData(File.ReadAllBytes(file.Full));
            sha.AppendData([0]);
        }
        return "sha256:" + Convert.ToHexStringLower(sha.GetHashAndReset());
    }

    /// <summary>Files that differ between two skill folders, as relative paths with +, - or ~.</summary>
    public static IReadOnlyList<string> Diff(string current, string incoming)
    {
        var a = Files(current).ToDictionary(f => f.Relative, f => f.Full, StringComparer.Ordinal);
        var b = Files(incoming).ToDictionary(f => f.Relative, f => f.Full, StringComparer.Ordinal);
        var result = new List<string>();
        foreach (var (path, full) in b)
        {
            if (!a.TryGetValue(path, out var old))
            {
                result.Add("+ " + path);
            }
            else if (!File.ReadAllBytes(old).AsSpan().SequenceEqual(File.ReadAllBytes(full)))
            {
                result.Add("~ " + path);
            }
        }
        result.AddRange(a.Keys.Where(p => !b.ContainsKey(p)).Select(p => "- " + p));
        return result.Order(StringComparer.Ordinal).ToList();
    }

    /// <summary>Replaces a skill folder's files with the incoming ones, keeping a backup.</summary>
    public static void Replace(string skillFolder, string incoming, SkillOrigin origin, string backupDirectory)
    {
        Directory.CreateDirectory(backupDirectory);
        var backup = Path.Combine(backupDirectory, Path.GetFileName(skillFolder));
        CopyFolder(skillFolder, backup);
        foreach (var entry in Directory.EnumerateFileSystemEntries(skillFolder))
        {
            if (Directory.Exists(entry))
            {
                Directory.Delete(entry, recursive: true);
            }
            else
            {
                File.Delete(entry);
            }
        }
        CopyFolder(incoming, skillFolder);
        WriteOrigin(skillFolder, origin with { Hash = Hash(skillFolder) });
    }

    private static IEnumerable<(string Relative, string Full)> Files(string folder) =>
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Select(f => (Relative: Path.GetRelativePath(folder, f).Replace('\\', '/'), Full: f))
            .Where(f => f.Relative != SourceFile && !f.Relative.Split('/').Any(SkippedFolders.Contains))
            .OrderBy(f => f.Relative, StringComparer.Ordinal);

    private static void CopyFolder(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var (relative, full) in Files(source))
        {
            var destination = Path.Combine(target, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(full, destination, overwrite: true);
        }
    }


}
