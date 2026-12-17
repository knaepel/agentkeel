using System.Text.RegularExpressions;

namespace AgentKeel.Core.Skills;

/// <summary>
/// Creates, moves and removes skill folders in the catalog. Links follow on the next skill apply; nothing here
/// touches an agent's folders except <see cref="TakeIntoCatalog"/>, which moves a local skill into the catalog.
/// </summary>
public sealed partial class SkillEditor(string skillsDirectory, string backupDirectory)
{
    /// <summary>The Agent Skills rule for names: lowercase letters, digits and single hyphens, at most 64 characters.</summary>
    public static bool IsValidName(string name) => name.Length is > 0 and <= 64 && ValidName().IsMatch(name);

    /// <summary>Scopes are plain folder names chosen by the user.</summary>
    public static bool IsValidScope(string scope) =>
        scope.Length > 0 && !scope.StartsWith('.') && scope.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && scope.IndexOfAny(['/', '\\']) < 0;

    public string FolderOf(string scope, string name) => Path.Combine(skillsDirectory, scope, name);

    /// <summary>Creates <c>skills/&lt;scope&gt;/&lt;name&gt;/SKILL.md</c> with valid front matter.</summary>
    public string Create(string scope, string name, string description)
    {
        Require(scope, name);
        var text = description.ReplaceLineEndings(" ").Trim();
        if (text.Length is 0 or > SkillFrontmatter.MaxDescriptionLength)
        {
            throw new InvalidOperationException($"A skill needs a description of 1 to {SkillFrontmatter.MaxDescriptionLength} characters.");
        }
        var folder = FolderOf(scope, name);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, SkillCatalog.SkillFile),
            $"---\nname: {name}\ndescription: {Quote(text)}\n---\n\n# {name}\n\nDescribe here what the agent should do.\n");
        return folder;
    }

    /// <summary>Moves a skill to another scope; the old links are replaced on the next apply.</summary>
    public string Move(string name, string fromScope, string toScope)
    {
        var source = FolderOf(fromScope, name);
        if (!Directory.Exists(source))
        {
            throw new InvalidOperationException($"There is no skill '{name}' in {fromScope}.");
        }
        Require(toScope, name, except: source);
        var target = FolderOf(toScope, name);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        MoveDirectory(source, target);
        return target;
    }

    /// <summary>Moves a skill folder into the backups; its links are removed on the next apply.</summary>
    public string Delete(string name, string scope)
    {
        var source = FolderOf(scope, name);
        if (!Directory.Exists(source))
        {
            throw new InvalidOperationException($"There is no skill '{name}' in {scope}.");
        }
        var target = Path.Combine(backupDirectory, "catalog", "skills", scope, name);
        if (Directory.Exists(target))
        {
            Directory.Delete(target, recursive: true);
        }
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        MoveDirectory(source, target);
        return target;
    }

    /// <summary>
    /// Moves a skill that exists only in an agent's folder into the catalog. The next apply links it back
    /// to where it was and to every other agent of the scope.
    /// </summary>
    public string TakeIntoCatalog(string localFolder, string scope)
    {
        var name = Path.GetFileName(localFolder.TrimEnd(Path.DirectorySeparatorChar));
        if (DirectoryLinks.Target(localFolder) is not null || !Directory.Exists(localFolder))
        {
            throw new InvalidOperationException($"{localFolder} is not a skill folder.");
        }
        Require(scope, name);
        var target = FolderOf(scope, name);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        MoveDirectory(localFolder, target);
        return target;
    }

    private void Require(string scope, string name, string? except = null)
    {
        if (!IsValidScope(scope))
        {
            throw new InvalidOperationException($"'{scope}' is not a usable group name: lowercase letters, digits and hyphens.");
        }
        if (!IsValidName(name))
        {
            throw new InvalidOperationException($"'{name}' is not a valid skill name: lowercase letters, digits and hyphens, at most 64 characters.");
        }
        if (Directory.Exists(skillsDirectory) && Directory.EnumerateDirectories(skillsDirectory)
                .Select(d => Path.Combine(d, name))
                .Any(d => Directory.Exists(d) && d != except))
        {
            throw new InvalidOperationException($"A skill named '{name}' already exists in the catalog.");
        }
    }

    /// <summary>Directory.Move fails across volumes (a synced catalog folder often is one), so copy then delete there.</summary>
    internal static void MoveDirectory(string source, string target)
    {
        try
        {
            Directory.Move(source, target);
        }
        catch (IOException)
        {
            DirectoryLinks.Copy(source, target);
            Directory.Delete(source, recursive: true);
        }
    }

    private static string Quote(string text) =>
        text.IndexOfAny([':', '#', '"', '\'']) >= 0 ? "\"" + text.Replace('"', '\'') + "\"" : text;

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex ValidName();
}
