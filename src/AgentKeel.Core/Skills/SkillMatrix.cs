using AgentKeel.Core.Environment;

namespace AgentKeel.Core.Skills;

public enum SkillCellState
{
    /// <summary>Nothing of that name in the folder.</summary>
    Missing,

    /// <summary>A link to the catalog skill.</summary>
    Linked,

    /// <summary>A real folder: a native skill or a stale copy.</summary>
    Copy,

    /// <summary>A link that leads somewhere other than the catalog skill.</summary>
    ForeignLink,
}

/// <param name="Scope">Catalog scope, or null for a skill that exists only in an agent folder.</param>
public sealed record SkillMatrixRow(string Name, string? Scope, IReadOnlyList<SkillCellState> Cells)
{
    public bool InCatalog => Scope is not null;
}

/// <summary>Skills × global skill folders: what each agent sees.</summary>
public static class SkillMatrix
{
    public static IReadOnlyList<SkillDirectory> Columns(HostEnvironment env, IReadOnlyList<string> disabledAgents) =>
        SkillLocations.GlobalDirectories(env).Where(d => d.AgentId is null || !disabledAgents.Contains(d.AgentId)).ToList();

    public static IReadOnlyList<SkillMatrixRow> Build(IReadOnlyList<SkillDirectory> columns, IReadOnlyList<CatalogSkill> skills)
    {
        var byName = skills.ToDictionary(s => s.Name, StringComparer.Ordinal);
        var names = new SortedSet<string>(byName.Keys, StringComparer.Ordinal);
        foreach (var column in columns.Where(c => Directory.Exists(c.Path)))
        {
            foreach (var entry in Directory.EnumerateFileSystemEntries(column.Path))
            {
                var name = Path.GetFileName(entry);
                if (!name.StartsWith('.') && name != "synced" && (DirectoryLinks.Target(entry) is not null || Directory.Exists(entry)))
                {
                    names.Add(name);
                }
            }
        }

        return names.Select(name =>
        {
            byName.TryGetValue(name, out var skill);
            var cells = columns.Select(c => State(Path.Combine(c.Path, name), skill)).ToList();
            return new SkillMatrixRow(name, skill?.Scope, cells);
        }).ToList();
    }

    public static string Symbol(SkillCellState state) => state switch
    {
        SkillCellState.Linked => "✓",
        SkillCellState.Copy => "copy",
        SkillCellState.ForeignLink => "≠",
        _ => "–",
    };

    private static SkillCellState State(string path, CatalogSkill? skill)
    {
        if (DirectoryLinks.Target(path) is not null)
        {
            return skill is not null && DirectoryLinks.PointsTo(path, skill.Path) ? SkillCellState.Linked : SkillCellState.ForeignLink;
        }
        return Directory.Exists(path) ? SkillCellState.Copy : SkillCellState.Missing;
    }
}
