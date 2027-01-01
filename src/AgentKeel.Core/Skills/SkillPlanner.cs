using AgentKeel.Core.Catalog;
using AgentKeel.Core.Environment;

namespace AgentKeel.Core.Skills;

public enum SkillActionKind
{
    /// <summary>Create a link where nothing exists.</summary>
    CreateLink,

    /// <summary>A link AgentKeel made points elsewhere: replace it.</summary>
    ReplaceLink,

    /// <summary>A real copy of a catalog skill in a global skill folder: back it up and link instead.</summary>
    ReplaceCopy,

    /// <summary>A real copy of a catalog skill where no link belongs: back it up and remove it.</summary>
    RemoveCopy,

    /// <summary>A link AgentKeel made that is no longer wanted.</summary>
    RemoveLink,

    /// <summary>Write a text file (exclude file, instruction file).</summary>
    WriteFile,
}

public sealed record SkillAction(SkillActionKind Kind, string Path, string? Target = null, string? Content = null, string? OldContent = null);

/// <summary>Everything a skill sync would do on this machine. Nothing has been changed yet.</summary>
/// <param name="Links">Link path → target after applying.</param>
/// <param name="Carried">State records kept as they are: their skill is currently invalid, or their agent is switched off.</param>
public sealed record SkillPlan(
    IReadOnlyList<SkillAction> Actions,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> Errors,
    IReadOnlyDictionary<string, string> Links,
    IReadOnlyDictionary<string, string> Carried,
    SkillLoadResult Catalog)
{
    public bool HasChanges => Actions.Count > 0;
}

/// <summary>What the planner needs: the machine, the catalog folder and the workspace folders per scope.</summary>
public sealed record SkillSetup(HostEnvironment Env, string CatalogRoot, IReadOnlyDictionary<string, string> Workspaces)
{
    /// <summary>Plan as if the catalog held no skill: every link AgentKeel made and its instruction block go.</summary>
    public bool Detach { get; init; }

    /// <summary>Agents AgentKeel leaves alone on this machine, by id.</summary>
    public IReadOnlyList<string> DisabledAgents { get; init; } = [];

    public bool LeavesAlone(string? agentId) => agentId is not null && DisabledAgents.Contains(agentId);

    public string SkillsDirectory => Path.Combine(CatalogRoot, "skills");

    public string GlobalInstructions => Path.Combine(CatalogRoot, "instructions", "global.md");
}

/// <summary>
/// Plans skill links like the MCP sync plans agent files: read everything first, change nothing, list
/// every action. Only links AgentKeel created (recorded in <see cref="SkillLinkState"/>, or pointing into
/// the catalog) are ever replaced or removed; everything else is reported and preserved.
/// </summary>
public sealed class SkillPlanner
{
    private const string ExcludeHeader = "# AgentKeel skill links";

    private readonly SkillSetup _setup;
    private readonly SkillLinkState _state;
    private readonly List<SkillAction> _actions = [];
    private readonly List<string> _warnings = [];
    private readonly List<string> _errors = [];
    private readonly Dictionary<string, string> _desired = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SortedSet<string>> _repoLinks = new(StringComparer.Ordinal);
    private readonly HashSet<string> _globalLinkDirectories = new(StringComparer.Ordinal);
    private readonly HashSet<string> _leftAlone = new(StringComparer.Ordinal);
    private SkillLoadResult _catalog = new([], []);

    private SkillPlanner(SkillSetup setup, SkillLinkState state)
    {
        _setup = setup;
        _state = state;
    }

    public static SkillPlan Plan(SkillSetup setup, SkillLinkState state) => new SkillPlanner(setup, state).Run();

    private SkillPlan Run()
    {
        if (!Directory.Exists(_setup.SkillsDirectory))
        {
            _errors.Add($"Skill catalog folder not found: {_setup.SkillsDirectory}. Is the shared folder available?");
            return Result(new Dictionary<string, string>());
        }
        _catalog = _setup.Detach ? new SkillLoadResult([], []) : SkillCatalog.Load(_setup.SkillsDirectory);
        foreach (var problem in _catalog.Problems)
        {
            _warnings.Add($"Skipping skill {problem.Scope}/{problem.Name}: {problem.Message}");
        }

        var workspaces = CheckWorkspaces();
        if (_errors.Count > 0)
        {
            return Result(new Dictionary<string, string>());
        }

        var all = SkillLocations.GlobalDirectories(_setup.Env);
        var global = all.Where(d => !_setup.LeavesAlone(d.AgentId)).ToList();
        _leftAlone.UnionWith(all.Except(global).Select(d => d.Path));
        foreach (var directory in global.Where(d => d.LinkTarget))
        {
            _globalLinkDirectories.Add(directory.Path);
            foreach (var skill in _catalog.Skills.Where(s => s.IsGlobal))
            {
                _desired[Path.Combine(directory.Path, skill.Name)] = skill.Path;
            }
        }

        var projectLocations = new List<string>();
        foreach (var (scope, workspace) in workspaces)
        {
            var repositories = GitRepositories.Find(workspace);
            var locations = new[] { workspace }.Concat(repositories).Distinct(StringComparer.Ordinal).ToList();
            projectLocations.AddRange(locations);
            var skills = _catalog.Skills.Where(s => s.Scope == scope).ToList();
            foreach (var location in locations)
            {
                _leftAlone.UnionWith(SkillLocations.ProjectDirectories.Where(d => _setup.LeavesAlone(d.AgentId)).Select(d => InProject(location, d)));
                PlanProjectLocation(location, skills, repositories.Contains(location, StringComparer.Ordinal));
            }
        }

        PlanLinks();
        PlanCopies(global);
        var carried = PlanStaleLinks(global, projectLocations);
        PlanExcludes();
        PlanInstructions();
        return Result(carried);
    }

    private SkillPlan Result(IReadOnlyDictionary<string, string> carried) =>
        new(_actions, _warnings, _errors, new Dictionary<string, string>(_desired), carried, _catalog);

    private List<(string Scope, string Folder)> CheckWorkspaces()
    {
        var result = new List<(string, string)>();
        foreach (var (scope, folder) in _setup.Workspaces.OrderBy(w => w.Key, StringComparer.Ordinal))
        {
            if (scope == CatalogServer.GlobalScope)
            {
                _errors.Add($"Scope '{scope}' is global and must not have a workspace folder.");
                continue;
            }
            if (!Directory.Exists(folder))
            {
                _errors.Add($"Workspace folder for '{scope}' not found: {folder}. Nothing is changed while it is missing.");
                continue;
            }
            result.Add((scope, Path.GetFullPath(folder)));
        }
        for (var i = 0; i < result.Count; i++)
        {
            for (var j = i + 1; j < result.Count; j++)
            {
                if (DirectoryLinks.IsInside(result[i].Item2, result[j].Item2) || DirectoryLinks.IsInside(result[j].Item2, result[i].Item2))
                {
                    _errors.Add($"Workspace folders of '{result[i].Item1}' and '{result[j].Item1}' overlap.");
                }
            }
        }
        return result;
    }

    private void PlanProjectLocation(string location, IReadOnlyList<CatalogSkill> skills, bool isRepository)
    {
        foreach (var skill in skills)
        {
            var claude = Path.Combine(location, ".claude", "skills", skill.Name);
            var projectSkill = DirectoryLinks.Exists(claude) && !IsManaged(claude);
            var projectSkillUsable = projectSkill && DirectoryLinks.IsRealDirectory(claude) && File.Exists(Path.Combine(claude, SkillCatalog.SkillFile));
            foreach (var directory in SkillLocations.ProjectDirectories.Where(d => !_setup.LeavesAlone(d.AgentId)))
            {
                var path = Path.Combine(InProject(location, directory), skill.Name);
                // A project's own skill of the same name wins; the .agents alias then points to it.
                var destination = projectSkillUsable && path != claude ? claude : skill.Path;
                if (DirectoryLinks.Exists(path) && !IsManaged(path) && !DirectoryLinks.PointsTo(path, destination))
                {
                    _warnings.Add($"Preserving project skill or foreign link: {path}");
                    continue;
                }
                _desired[path] = destination;
                if (isRepository)
                {
                    Patterns(location).Add("/" + directory.RelativePath + "/" + skill.Name);
                }
            }
        }
    }

    private static string InProject(string location, ProjectSkillDirectory directory) =>
        Path.Combine(location, directory.RelativePath.Replace('/', Path.DirectorySeparatorChar));

    private SortedSet<string> Patterns(string repository)
    {
        if (!_repoLinks.TryGetValue(repository, out var set))
        {
            set = new SortedSet<string>(StringComparer.Ordinal);
            _repoLinks[repository] = set;
        }
        return set;
    }

    private void PlanLinks()
    {
        foreach (var (path, target) in _desired.OrderBy(d => d.Key, StringComparer.Ordinal))
        {
            if (DirectoryLinks.PointsTo(path, target))
            {
                continue;
            }
            var parent = Path.GetDirectoryName(path)!;
            if (Directory.Exists(parent) && DirectoryLinks.IsInside(parent, _setup.CatalogRoot))
            {
                _warnings.Add($"Skill folder points into the catalog; preserving: {parent}");
                continue;
            }
            if (!DirectoryLinks.Exists(path))
            {
                _actions.Add(new SkillAction(SkillActionKind.CreateLink, path, target));
            }
            else if (DirectoryLinks.Target(path) is not null)
            {
                // Unmanaged links were filtered out while collecting, except in global folders.
                if (IsManaged(path))
                {
                    _actions.Add(new SkillAction(SkillActionKind.ReplaceLink, path, target));
                }
                else
                {
                    _warnings.Add($"Foreign link blocks a catalog skill; preserving: {path}");
                }
            }
            else if (DirectoryLinks.IsRealDirectory(path) && _globalLinkDirectories.Contains(parent))
            {
                _actions.Add(new SkillAction(SkillActionKind.ReplaceCopy, path, target));
            }
            else
            {
                _warnings.Add($"Something else blocks a catalog skill; preserving: {path}");
            }
        }
    }

    private void PlanCopies(IReadOnlyList<SkillDirectory> global)
    {
        var known = _catalog.Skills.Select(s => s.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var directory in global)
        {
            if (!Directory.Exists(directory.Path) || DirectoryLinks.IsInside(directory.Path, _setup.CatalogRoot))
            {
                continue;
            }
            foreach (var path in Directory.EnumerateFileSystemEntries(directory.Path).Order(StringComparer.Ordinal))
            {
                var name = Path.GetFileName(path);
                if (name.StartsWith('.') || name == "synced" || !DirectoryLinks.IsRealDirectory(path)
                    || !File.Exists(Path.Combine(path, SkillCatalog.SkillFile)) || _desired.ContainsKey(path))
                {
                    continue;
                }
                if (known.Contains(name))
                {
                    _actions.Add(new SkillAction(SkillActionKind.RemoveCopy, path));
                }
                else
                {
                    _warnings.Add($"Unknown skill; move it into the catalog by hand if it should be shared: {path}");
                }
            }
        }
    }

    private Dictionary<string, string> PlanStaleLinks(IReadOnlyList<SkillDirectory> global, IReadOnlyList<string> projectLocations)
    {
        var carried = new Dictionary<string, string>(StringComparer.Ordinal);
        var candidates = new SortedSet<string>(_state.Links.Keys, StringComparer.Ordinal);
        var folders = new HashSet<string>(StringComparer.Ordinal);
        folders.UnionWith(global.Select(d => d.Path));
        folders.UnionWith(_desired.Keys.Select(p => Path.GetDirectoryName(p)!));
        foreach (var location in projectLocations)
        {
            folders.UnionWith(SkillLocations.ProjectDirectories.Select(d => InProject(location, d)));
        }
        foreach (var folder in folders.Where(Directory.Exists))
        {
            candidates.UnionWith(Directory.EnumerateFileSystemEntries(folder).Where(p => DirectoryLinks.Target(p) is not null));
        }

        foreach (var path in candidates)
        {
            if (_desired.ContainsKey(path) || !IsManaged(path))
            {
                continue;
            }
            if (_catalog.HeldNames.Contains(Path.GetFileName(path)) || _leftAlone.Contains(Path.GetDirectoryName(path)!))
            {
                if (_state.Links.TryGetValue(path, out var recorded))
                {
                    carried[path] = recorded;
                }
                continue;
            }
            var parent = Path.GetDirectoryName(path)!;
            if (DirectoryLinks.IsInside(parent, _setup.CatalogRoot))
            {
                continue;
            }
            _actions.Add(new SkillAction(SkillActionKind.RemoveLink, path));
        }
        return carried;
    }

    private void PlanExcludes()
    {
        var files = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);
        foreach (var (repository, patterns) in _repoLinks.OrderBy(r => r.Key, StringComparer.Ordinal))
        {
            var file = GitRepositories.ExcludeFile(repository);
            if (file is null)
            {
                _warnings.Add($"Cannot find the git directory of {repository}; links there are not excluded from git.");
                continue;
            }
            if (!files.TryGetValue(file, out var set))
            {
                set = new SortedSet<string>(StringComparer.Ordinal) { SkillLocations.WorktreesExclude };
                files[file] = set;
            }
            set.UnionWith(patterns);
        }

        foreach (var (file, patterns) in files)
        {
            var content = File.Exists(file) ? File.ReadAllText(file) : string.Empty;
            var present = content.Split('\n').Select(l => l.TrimEnd('\r')).ToHashSet(StringComparer.Ordinal);
            var missing = patterns.Where(p => !present.Contains(p)).ToList();
            if (missing.Count == 0)
            {
                continue;
            }
            var updated = content
                + (content.Length > 0 && !content.EndsWith('\n') ? "\n" : string.Empty)
                + (present.Contains(ExcludeHeader) ? string.Empty : (content.Length > 0 ? "\n" : string.Empty) + ExcludeHeader + "\n")
                + string.Join('\n', missing) + "\n";
            _actions.Add(new SkillAction(SkillActionKind.WriteFile, file, Content: updated, OldContent: File.Exists(file) ? content : null));
        }
    }

    private void PlanInstructions()
    {
        var body = File.Exists(_setup.GlobalInstructions)
            ? File.ReadAllText(_setup.GlobalInstructions)
            : InstructionBlock.DefaultBody(_setup.SkillsDirectory);
        foreach (var file in SkillLocations.InstructionFiles(_setup.Env).Where(f => !_setup.LeavesAlone(f.AgentId)).Select(f => f.Path))
        {
            // Only agents that are installed get the block; creating their folder would fake an installation.
            if (!Directory.Exists(Path.GetDirectoryName(file)))
            {
                continue;
            }
            var content = File.Exists(file) ? File.ReadAllText(file) : null;
            try
            {
                var updated = _setup.Detach ? InstructionBlock.Remove(content ?? string.Empty) : InstructionBlock.Apply(content ?? string.Empty, body);
                if (updated != (content ?? (_setup.Detach ? string.Empty : null)))
                {
                    _actions.Add(new SkillAction(SkillActionKind.WriteFile, file, Content: updated, OldContent: content));
                }
            }
            catch (FormatException e)
            {
                _errors.Add($"{file}: {e.Message}");
            }
        }
    }

    /// <summary>A link AgentKeel owns: recorded with its current target, or pointing into the catalog's skills.</summary>
    private bool IsManaged(string path)
    {
        var target = DirectoryLinks.Target(path);
        if (target is null)
        {
            return false;
        }
        return DirectoryLinks.IsInside(target, _setup.SkillsDirectory)
            || _state.Links.TryGetValue(path, out var recorded) && DirectoryLinks.SamePath(target, recorded);
    }
}
