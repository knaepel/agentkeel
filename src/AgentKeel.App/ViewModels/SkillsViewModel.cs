using System.Collections.ObjectModel;
using AgentKeel.Core.Catalog;
using AgentKeel.Core.Skills;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AgentKeel.App.ViewModels;

/// <summary>A line in the skill list: a skill, a problem, a local skill, or a heading.</summary>
public sealed record SkillListItem(string Name, string Title, bool IsHeader, string Badge = "", string? Scope = null, string? Path = null, string? Problem = null, bool IsLocal = false)
{
    public bool IsSkill => !IsHeader;

    public bool HasBadge => Badge.Length > 0;

    public Avalonia.Media.IBrush BadgeBackground => Tones.Background(Badge == "+" ? Tone.Info : Tone.Warn);

    public Avalonia.Media.IBrush BadgeForeground => Tones.Foreground(Badge == "+" ? Tone.Info : Tone.Warn);

    public string Heading => Title.ToUpper(System.Globalization.CultureInfo.CurrentCulture);
}

/// <summary>One agent's view of one skill, in plain words.</summary>
public sealed record SkillCell(string Text, Tone Tone, string Tooltip)
{
    public IBrush Background => Tones.Background(Tone);

    public IBrush Foreground => Tones.Foreground(Tone);
}

/// <summary>A matrix row: a skill, or a group heading when <see cref="IsHeader"/>.</summary>
public sealed record SkillRow(string Name, string Note, bool IsHeader, IReadOnlyList<SkillCell> Cells)
{
    public bool IsSkill => !IsHeader;

    public string Heading => Name.ToUpper(System.Globalization.CultureInfo.CurrentCulture);
}

/// <summary>Skills: list with detail and actions (new, move, delete, take into catalog), or the matrix.</summary>
public sealed partial class SkillsViewModel(MainWindowViewModel shell) : ObservableObject, IPage
{
    /// <summary>Agents and the global skill folders they read, in column order.</summary>
    private static readonly (string Name, string[] Folders)[] AgentColumns =
    [
        ("Claude Code", ["claude"]),
        ("Codex", ["agents", "codex"]),
        ("OpenCode", ["agents", "opencode", "claude"]),
        ("pi", ["agents", "pi"]),
        ("Vibe", ["vibe", "agents"]),
        ("Grok CLI", ["grok", "agents", "claude"]),
    ];

    [ObservableProperty] private SkillListItem? _selected;
    [ObservableProperty] private bool _isMatrix;
    [ObservableProperty] private bool _hasDetail;
    [ObservableProperty] private string _detailTitle = string.Empty;
    [ObservableProperty] private string _detailGroup = string.Empty;
    [ObservableProperty] private string _detailDescription = string.Empty;
    [ObservableProperty] private string _detailScopeHint = string.Empty;
    [ObservableProperty] private string _detailLinks = string.Empty;
    [ObservableProperty] private string _detailSeenBy = string.Empty;
    [ObservableProperty] private string _detailProblem = string.Empty;
    [ObservableProperty] private bool _detailIsLocal;
    [ObservableProperty] private bool _detailInCatalog;

    public ObservableCollection<SkillListItem> Items { get; } = [];

    public ObservableCollection<SkillRow> Rows { get; } = [];

    public IReadOnlyList<string> Columns { get; } = AgentColumns.Select(c => c.Name).ToList();

    public bool IsList => !IsMatrix;

    public bool HasProblem => DetailProblem.Length > 0;

    partial void OnDetailProblemChanged(string value) => OnPropertyChanged(nameof(HasProblem));

    partial void OnIsMatrixChanged(bool value) => OnPropertyChanged(nameof(IsList));

    partial void OnSelectedChanged(SkillListItem? value)
    {
        if (value is { IsHeader: true })
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() => Selected = null);
            return;
        }
        LoadDetail(value);
    }

    private SkillLoadResult? _check;
    private IReadOnlyList<SkillMatrixRow> _matrix = [];

    public void Refresh()
    {
        Items.Clear();
        Rows.Clear();
        if (shell.Linker is not { } linker)
        {
            HasDetail = false;
            return;
        }
        var keep = Selected;
        _check = linker.Check();
        _matrix = linker.Matrix();
        FillList();
        FillMatrix();
        Selected = (keep is null ? null : Items.FirstOrDefault(i => i.IsSkill && i.Name == keep.Name && i.IsLocal == keep.IsLocal))
            ?? Items.FirstOrDefault(i => i.IsSkill);
        if (Selected is null)
        {
            HasDetail = false;
        }
    }

    private void FillList()
    {
        if (_check is null)
        {
            return;
        }
        if (_check.Problems.Count > 0)
        {
            Items.Add(new SkillListItem(string.Empty, L.Problems.ToUpperInvariant(), true));
            foreach (var problem in _check.Problems.GroupBy(p => (p.Scope, p.Name)))
            {
                Items.Add(new SkillListItem(problem.Key.Name, problem.Key.Name, false, "!", problem.Key.Scope, problem.First().Path,
                    string.Join("; ", problem.Select(p => p.Message))));
            }
        }
        var missing = MissingNames();
        foreach (var group in _check.Skills.GroupBy(s => s.Scope)
                     .OrderBy(g => g.Key == CatalogServer.GlobalScope ? 0 : 1)
                     .ThenBy(g => g.Key, StringComparer.Ordinal))
        {
            var title = L.GroupTitle(group.Key).ToUpperInvariant();
            Items.Add(new SkillListItem(string.Empty, group.Key == CatalogServer.GlobalScope ? title : $"{title} ({L.ProjectsOnlySuffix})", true));
            foreach (var skill in group)
            {
                Items.Add(new SkillListItem(skill.Name, skill.Name, false, missing.Contains(skill.Name) ? "+" : string.Empty, skill.Scope, skill.Path));
            }
        }
        var local = _matrix.Where(r => !r.InCatalog && r.Cells.Any(c => c == SkillCellState.Copy)).ToList();
        if (local.Count > 0)
        {
            Items.Add(new SkillListItem(string.Empty, L.NotInCatalog.ToUpperInvariant(), true));
            var columns = SkillMatrix.Columns(shell.Service.Env, shell.Service.Settings.DisabledAgents);
            foreach (var row in local)
            {
                var folder = columns.Select((c, i) => (c, i)).First(x => row.Cells[x.i] == SkillCellState.Copy).c.Path;
                Items.Add(new SkillListItem(row.Name, row.Name, false, string.Empty, null, Path.Combine(folder, row.Name), IsLocal: true));
            }
        }
    }

    /// <summary>Skills that get a new link when the user applies.</summary>
    private HashSet<string> MissingNames() =>
        (shell.SkillPlan?.Actions ?? [])
            .Where(a => a.Kind is SkillActionKind.CreateLink or SkillActionKind.ReplaceLink or SkillActionKind.ReplaceCopy)
            .Select(a => Path.GetFileName(a.Path))
            .ToHashSet(StringComparer.Ordinal);

    private void LoadDetail(SkillListItem? item)
    {
        if (item is null)
        {
            HasDetail = false;
            return;
        }
        HasDetail = true;
        DetailTitle = item.Name;
        DetailIsLocal = item.IsLocal;
        DetailInCatalog = !item.IsLocal;
        DetailProblem = item.Problem ?? string.Empty;
        DetailGroup = item.Scope is null ? L.NotInCatalog : $"{L.Group}: {L.GroupTitle(item.Scope)}";
        DetailScopeHint = item.IsLocal ? L.SkillLocalText
            : L.SkillScopeHint(item.Scope is null or CatalogServer.GlobalScope ? null : shell.Service.Settings.Workspaces.GetValueOrDefault(item.Scope) ?? L.NoFolder);
        DetailDescription = Description(item.Path);
        var links = shell.SkillPlan?.Links.Count(l => Path.GetFileName(l.Key) == item.Name) ?? 0;
        DetailLinks = item.IsLocal || item.Problem is not null ? string.Empty : L.SkillLinkedIn(links);
        var row = _matrix.FirstOrDefault(r => r.Name == item.Name);
        var seen = row is null ? [] : AgentColumns.Where(a => Seen(row, a.Folders)).Select(a => a.Name).ToList();
        DetailSeenBy = seen.Count == 0 ? string.Empty : L.SkillSeenBy + ": " + string.Join(", ", seen);
        if (item.Problem is not null)
        {
            DetailScopeHint = string.Empty;
        }
    }

    private bool Seen(SkillMatrixRow row, string[] folders)
    {
        var columns = SkillMatrix.Columns(shell.Service.Env, shell.Service.Settings.DisabledAgents).Select(c => c.Id).ToList();
        return folders.Any(f => columns.IndexOf(f) is var i and >= 0 && row.Cells[i] != SkillCellState.Missing) || row.Scope is not null && row.Scope != CatalogServer.GlobalScope;
    }

    private static string Description(string? folder)
    {
        var file = folder is null ? null : Path.Combine(folder, SkillCatalog.SkillFile);
        if (file is null || !File.Exists(file))
        {
            return string.Empty;
        }
        var (frontmatter, _) = SkillFrontmatter.Parse(File.ReadAllText(file));
        return frontmatter?.Description ?? string.Empty;
    }

    private void FillMatrix()
    {
        var folders = SkillMatrix.Columns(shell.Service.Env, shell.Service.Settings.DisabledAgents).Select(c => c.Id).ToList();
        foreach (var group in _matrix.GroupBy(r => r.Scope)
                     .OrderBy(g => g.Key switch { CatalogServer.GlobalScope => 0, null => 9, _ => 1 })
                     .ThenBy(g => g.Key, StringComparer.Ordinal))
        {
            var note = group.Key is null or CatalogServer.GlobalScope ? string.Empty
                : shell.Service.Settings.Workspaces.GetValueOrDefault(group.Key) ?? L.NoFolder;
            Rows.Add(new SkillRow(L.GroupTitle(group.Key), note, true, []));
            foreach (var row in group.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase))
            {
                var state = folders.Zip(row.Cells).ToDictionary(p => p.First, p => p.Second);
                Rows.Add(new SkillRow(row.Name, string.Empty, false, AgentColumns.Select(a => Cell(row, a.Folders, state)).ToList()));
            }
        }
    }

    private static SkillCell Cell(SkillMatrixRow row, string[] agentFolders, Dictionary<string, SkillCellState> state)
    {
        var seen = agentFolders.Select(f => state.GetValueOrDefault(f)).ToList();
        if (!row.InCatalog)
        {
            return seen.Any(s => s != SkillCellState.Missing)
                ? new SkillCell(L.SkillCellLocal, Tone.Neutral, L.SkillCellLocalTip)
                : new SkillCell(string.Empty, Tone.None, string.Empty);
        }
        if (seen.Contains(SkillCellState.Copy))
        {
            return new SkillCell(L.SkillCellCopy, Tone.Warn, L.SkillCellCopyTip);
        }
        if (row.Scope != CatalogServer.GlobalScope)
        {
            return new SkillCell(L.SkillCellRepos, Tone.Neutral, L.SkillCellReposTip);
        }
        return seen.Contains(SkillCellState.Linked)
            ? new SkillCell(L.SkillCellLinked, Tone.Ok, L.SkillCellLinkedTip)
            : new SkillCell(L.SkillCellMissing, Tone.Info, L.SkillCellMissingTip);
    }

    public void Select(string name)
    {
        IsMatrix = false;
        Selected = Items.FirstOrDefault(i => i.IsSkill && i.Name == name);
    }

    private SkillEditor? Editor() => shell.Linker is { } linker ? new SkillEditor(linker.Setup.SkillsDirectory, shell.BackupFolder()) : null;

    private List<string> Scopes() => (shell.Service.Catalog?.Scopes() ?? [CatalogServer.GlobalScope]).ToList();

    [RelayCommand]
    private void ToggleView() => IsMatrix = !IsMatrix;

    /// <summary>Compares skills taken from a repository with their source and offers the new versions.</summary>
    [RelayCommand]
    private async Task CheckUpdatesAsync()
    {
        if (shell.Linker is not { } linker)
        {
            shell.Notify(L.NoCatalog, true);
            return;
        }
        shell.Notify(LA.CheckingUpdates);
        using var http = AgentKeel.Core.Intake.IntakeResolver.CreateHttpClient();
        var resolver = new AgentKeel.Core.Intake.IntakeResolver(http, shell.Service.Env.Combine(shell.Service.Paths.StateDirectory, "intake"));
        var skills = linker.Check().Skills.Select(s => (s.Name, s.Scope, s.Path)).ToList();
        var updates = await resolver.CheckUpdatesAsync(skills, CancellationToken.None);
        if (updates.Count == 0)
        {
            shell.Notify(LA.NoUpdates);
            return;
        }
        var changed = updates.Where(u => u.State == AgentKeel.Core.Intake.SkillUpdateState.Changed).ToList();
        var lines = updates.Select(u => u.State switch
        {
            AgentKeel.Core.Intake.SkillUpdateState.UpToDate => $"✓ {u.Name}: " + L.T("up to date", "aktuell"),
            AgentKeel.Core.Intake.SkillUpdateState.Failed => $"! {u.Name}: {u.Message}",
            AgentKeel.Core.Intake.SkillUpdateState.LocallyModified => $"~ {u.Name}: " + L.T("new version, but edited in the catalog (kept)", "neue Version, aber im Katalog bearbeitet (bleibt)"),
            _ => $"~ {u.Name}: " + L.T("new version", "neue Version") + " (" + string.Join(", ", u.Changes) + ")",
        });
        shell.Notify(string.Empty);
        shell.Ask(new DialogViewModel
        {
            Title = LA.UpdatesTitle,
            Message = string.Join("\n", lines),
            ConfirmText = changed.Count > 0 ? LA.TakeUpdates : null,
            CancelText = L.T("Close", "Schließen"),
            OnConfirm = _ =>
            {
                var backups = shell.BackupFolder();
                foreach (var update in changed)
                {
                    AgentKeel.Core.Intake.SkillImport.Replace(update.Folder, update.Incoming!, update.NewOrigin!, backups);
                }
                shell.Notify(LA.UpdatesTaken(changed.Count));
                shell.Refresh();
                return null;
            },
        });
    }

    [RelayCommand]
    private void AskNew()
    {
        if (Editor() is not { } editor)
        {
            shell.Notify(L.NoCatalog, true);
            return;
        }
        var scopes = Scopes();
        shell.Ask(new DialogViewModel
        {
            Title = L.NewSkillTitle,
            Fields =
            [
                new DialogField(L.Group, CatalogServer.GlobalScope, options: scopes),
                new DialogField(L.Name, hint: L.SkillNameHint),
                new DialogField(L.Description, hint: L.SkillDescriptionHint),
            ],
            ConfirmText = L.Save,
            OnConfirm = d =>
            {
                var name = d[1].Trim();
                if (!SkillEditor.IsValidName(name))
                {
                    return L.SkillNameInvalid;
                }
                if (_check?.Skills.Any(s => s.Name == name) == true || _check?.HeldNames.Contains(name) == true)
                {
                    return L.SkillNameTaken(name);
                }
                if (d[2].Trim().Length == 0)
                {
                    return L.SkillDescriptionMissing;
                }
                var folder = editor.Create(d[0], name, d[2]);
                shell.Notify(L.SkillCreated(d[1].Trim()));
                shell.Refresh();
                Select(d[1].Trim());
                Launcher.Open(Path.Combine(folder, SkillCatalog.SkillFile));
                return null;
            },
        });
    }

    private SkillListItem? Current => Selected is { IsHeader: false } item ? item : null;

    [RelayCommand]
    private void OpenSkillFile()
    {
        if (Current?.Path is { } path)
        {
            Launcher.Open(Path.Combine(path, SkillCatalog.SkillFile));
        }
    }

    [RelayCommand]
    private void ShowFolder()
    {
        if (Current?.Path is { } path)
        {
            Launcher.Open(path);
        }
    }

    [RelayCommand]
    private void AskMove()
    {
        if (Current is not { Scope: { } scope } item || Editor() is not { } editor)
        {
            return;
        }
        shell.Ask(new DialogViewModel
        {
            Title = L.MoveToGroup.TrimEnd('…'),
            Fields = [new DialogField(L.Group, scope, options: Scopes())],
            ConfirmText = L.Save,
            OnConfirm = d =>
            {
                if (d[0] == scope)
                {
                    return null;
                }
                editor.Move(item.Name, scope, d[0]);
                shell.Notify(L.SkillMoved(item.Name, d[0]));
                shell.Refresh();
                Select(item.Name);
                return null;
            },
        });
    }

    [RelayCommand]
    private void AskDelete()
    {
        if (Current is not { Scope: { } scope } item || Editor() is not { } editor)
        {
            return;
        }
        shell.Ask(new DialogViewModel
        {
            Title = L.SkillDeleteTitle(item.Name),
            Message = L.SkillDeleteText,
            ConfirmText = L.Delete.TrimEnd('…'),
            IsDanger = true,
            OnConfirm = _ =>
            {
                editor.Delete(item.Name, scope);
                Selected = null;
                shell.Refresh();
                return null;
            },
        });
    }

    [RelayCommand]
    private void AskTakeIntoCatalog()
    {
        if (Current is not { IsLocal: true, Path: { } path } item || Editor() is not { } editor)
        {
            return;
        }
        shell.Ask(new DialogViewModel
        {
            Title = L.TakeIntoCatalog,
            Message = path,
            Fields = [new DialogField(L.Group, CatalogServer.GlobalScope, options: Scopes())],
            ConfirmText = L.TakeIntoCatalog,
            OnConfirm = d =>
            {
                editor.TakeIntoCatalog(path, d[0]);
                shell.Refresh();
                Select(item.Name);
                return null;
            },
        });
    }
}
