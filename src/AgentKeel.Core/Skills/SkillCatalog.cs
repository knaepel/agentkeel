using AgentKeel.Core.Catalog;

namespace AgentKeel.Core.Skills;

/// <summary>A valid skill in the catalog: <c>skills/&lt;scope&gt;/&lt;name&gt;/SKILL.md</c>.</summary>
public sealed record CatalogSkill(string Name, string Scope, string Path)
{
    public bool IsGlobal => Scope == CatalogServer.GlobalScope;
}

/// <summary>A skill folder that is left alone, and why.</summary>
public sealed record SkillProblem(string Name, string Scope, string Path, string Message);

public sealed record SkillLoadResult(IReadOnlyList<CatalogSkill> Skills, IReadOnlyList<SkillProblem> Problems)
{
    /// <summary>Names of skill folders that exist but are skipped; their existing links stay untouched.</summary>
    public IReadOnlySet<string> HeldNames { get; } = Problems.Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
}

public static class SkillCatalog
{
    public const string SkillFile = "SKILL.md";

    /// <summary>Finds every skill below <paramref name="skillsDirectory"/>, validating its front matter.</summary>
    public static SkillLoadResult Load(string skillsDirectory)
    {
        var found = new List<CatalogSkill>();
        var problems = new List<SkillProblem>();
        if (!Directory.Exists(skillsDirectory))
        {
            return new SkillLoadResult(found, problems);
        }

        foreach (var scopeDir in Directory.EnumerateDirectories(skillsDirectory).Order(StringComparer.Ordinal))
        {
            var scope = System.IO.Path.GetFileName(scopeDir);
            if (scope.StartsWith('.'))
            {
                continue;
            }
            foreach (var skillDir in Directory.EnumerateDirectories(scopeDir).Order(StringComparer.Ordinal))
            {
                var name = System.IO.Path.GetFileName(skillDir);
                if (name.StartsWith('.'))
                {
                    continue;
                }
                var file = System.IO.Path.Combine(skillDir, SkillFile);
                if (!File.Exists(file))
                {
                    problems.Add(new SkillProblem(name, scope, skillDir, $"no {SkillFile}"));
                    continue;
                }
                var messages = SkillFrontmatter.Validate(File.ReadAllText(file), name);
                if (messages.Count > 0)
                {
                    problems.AddRange(messages.Select(m => new SkillProblem(name, scope, skillDir, m)));
                    continue;
                }
                found.Add(new CatalogSkill(name, scope, System.IO.Path.GetFullPath(skillDir)));
            }
        }

        var duplicates = found.GroupBy(s => s.Name, StringComparer.Ordinal).Where(g => g.Count() > 1).ToList();
        foreach (var group in duplicates)
        {
            var scopes = string.Join(", ", group.Select(s => s.Scope));
            problems.AddRange(group.Select(s => new SkillProblem(s.Name, s.Scope, s.Path, $"name exists in several scopes: {scopes}")));
        }
        var duplicateNames = duplicates.Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        var skills = found.Where(s => !duplicateNames.Contains(s.Name)).OrderBy(s => s.Name, StringComparer.Ordinal).ToList();
        return new SkillLoadResult(skills, problems);
    }
}
