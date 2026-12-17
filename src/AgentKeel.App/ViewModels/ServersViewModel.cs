using System.Collections.ObjectModel;
using AgentKeel.Core;
using AgentKeel.Core.Catalog;
using AgentKeel.Core.Doctor;
using AgentKeel.Core.Matrix;
using AgentKeel.Core.Mcp;
using AgentKeel.Core.Sync;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AgentKeel.App.ViewModels;

/// <summary>A line in the server list: a server, or a group heading.</summary>
public sealed record ServerListItem(string Name, string Title, bool IsHeader, string Badge = "")
{
    public bool IsServer => !IsHeader;

    public bool HasBadge => Badge.Length > 0;

    public Avalonia.Media.IBrush BadgeBackground => Tones.Background(Badge == "+" ? Tone.Info : Tone.Warn);

    public Avalonia.Media.IBrush BadgeForeground => Tones.Foreground(Badge == "+" ? Tone.Info : Tone.Warn);

    public string Heading => Title.ToUpper(System.Globalization.CultureInfo.CurrentCulture);
}

/// <summary>How one agent has the selected server, why, and what can be done about it.</summary>
public sealed partial class ServerAgentRow : ObservableObject
{
    [ObservableProperty] private bool _showDifferences;

    public required string AgentId { get; init; }

    public required string AgentName { get; init; }

    public required string StateText { get; init; }

    public required string StateTip { get; init; }

    public required Tone Tone { get; init; }

    public IBrush Background => Tones.Background(Tone);

    public IBrush Foreground => Tones.Foreground(Tone);

    public IBrush BorderBrush => Tones.Border(Tone);

    public string Reason { get; init; } = string.Empty;

    public string Summary { get; init; } = string.Empty;

    public string Differences { get; init; } = string.Empty;

    public bool CanTurnOn { get; init; }

    public bool CanTurnOff { get; init; }

    public bool CanAdopt { get; init; }

    public bool CanOverwrite { get; init; }

    public bool Overwriting { get; init; }

    public bool HasDifferences => Differences.Length > 0;

    public bool HasSummary => Summary.Length > 0;
}

/// <summary>MCP servers: a list with a detail pane (settings, agents, test), or the matrix.</summary>
public sealed partial class ServersViewModel(MainWindowViewModel shell) : ObservableObject, IPage
{
    [ObservableProperty] private string _search = string.Empty;
    [ObservableProperty] private bool _onlyProblems;
    [ObservableProperty] private bool _isEmpty;
    [ObservableProperty] private ServerListItem? _selected;
    [ObservableProperty] private bool _isMatrix;
    [ObservableProperty] private int _detailTab;
    [ObservableProperty] private bool _hasDetail;
    [ObservableProperty] private bool _inCatalog;
    [ObservableProperty] private string _detailTitle = string.Empty;
    [ObservableProperty] private string _detailSubtitle = string.Empty;
    [ObservableProperty] private string _testText = string.Empty;
    [ObservableProperty] private string _testHint = string.Empty;
    [ObservableProperty] private bool _testing;

    private bool _loading;

    public ObservableCollection<ServerListItem> Items { get; } = [];

    public ObservableCollection<ServerAgentRow> AgentRows { get; } = [];

    public ObservableCollection<AgentColumn> Columns { get; } = [];

    public ObservableCollection<ServerRowViewModel> Rows { get; } = [];

    public ServerEditorViewModel Editor { get; } = new();

    public static IReadOnlyList<LegendItem> Legend { get; } =
        [.. new[] { CellState.Match, CellState.Differs, CellState.Missing, CellState.Disabled, CellState.Excluded, CellState.Projects, CellState.Unsupported }.Select(LegendItem.For)];

    public bool IsList => !IsMatrix;

    partial void OnIsMatrixChanged(bool value) => OnPropertyChanged(nameof(IsList));

    partial void OnSearchChanged(string value) => FillList();

    partial void OnOnlyProblemsChanged(bool value) => FillList();

    partial void OnSelectedChanged(ServerListItem? value)
    {
        if (_loading)
        {
            return;
        }
        if (value is { IsHeader: true })
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() => Selected = null);
            return;
        }
        LoadDetail(value?.Name);
    }

    private CatalogServer? EntryOf(string name) => shell.Catalog.Servers.FirstOrDefault(s => s.Name == name);

    private IReadOnlyList<MatrixRow> _matrix = [];

    public void Refresh()
    {
        Editor.FolderOfScope = scope => shell.Service.Settings.Workspaces.GetValueOrDefault(scope);
        _matrix = shell.HasCatalog ? shell.Service.Matrix(shell.Snapshots, shell.Catalog) : [];
        FillMatrix();
        FillList();
        if (Selected is not null || DetailTitle != L.NewServerTitle)
        {
            LoadDetail(Selected?.Name);
        }
    }

    /// <summary>! for something to fix (difference, conflict, failed test), + for a server that only waits to be applied.</summary>
    private string Badge(string name)
    {
        var row = _matrix.FirstOrDefault(r => r.Name == name);
        var problem = row is not null && row.Cells.Any(c => c.State == CellState.Differs)
            || shell.Plans.Any(p => p.Conflicts.Any(c => c.Name == name))
            || shell.TestResults.TryGetValue(name, out var test) && !test.Ok && test.Status != DoctorStatus.NeedsAuth;
        return problem ? "!" : row is { HasDrift: true } ? "+" : string.Empty;
    }

    private void FillList()
    {
        var keep = Selected?.Name;
        _loading = true;
        Items.Clear();
        var scopeOf = shell.Catalog.Servers.ToDictionary(s => s.Name, s => s.Scope);
        var groups = _matrix
            .Where(r => Search.Length == 0 || r.Name.Contains(Search, StringComparison.OrdinalIgnoreCase))
            .Where(r => !OnlyProblems || Badge(r.Name) == "!")
            .GroupBy(r => scopeOf.GetValueOrDefault(r.Name))
            .OrderBy(g => g.Key switch { CatalogServer.GlobalScope => 0, null => 9, _ => 1 })
            .ThenBy(g => g.Key, StringComparer.Ordinal);
        foreach (var group in groups)
        {
            Items.Add(new ServerListItem(string.Empty, GroupHeading(group.Key), true));
            foreach (var row in group.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase))
            {
                Items.Add(new ServerListItem(row.Name, row.Name, false, Badge(row.Name)));
            }
        }
        Selected = Items.FirstOrDefault(i => i.IsServer && i.Name == keep) ?? Items.FirstOrDefault(i => i.IsServer);
        // Empty means no server anywhere, not a search without a match.
        IsEmpty = _matrix.Count == 0;
        _loading = false;
    }

    private string GroupHeading(string? scope)
    {
        var title = L.GroupTitle(scope).ToUpperInvariant();
        return scope is null or CatalogServer.GlobalScope || shell.Catalog.Servers.Any(s => s.Scope == scope && s.IsGlobal)
            ? title
            : $"{title} ({L.ProjectsOnlySuffix})";
    }

    private void FillMatrix()
    {
        Columns.Clear();
        foreach (var s in shell.Snapshots)
        {
            Columns.Add(new AgentColumn(s.Agent.Id, s.Agent.ShortName, s.Agent.DisplayName));
        }
        Rows.Clear();
        var scopeOf = shell.Catalog.Servers.ToDictionary(s => s.Name, s => s.Scope);
        foreach (var group in _matrix.GroupBy(r => scopeOf.GetValueOrDefault(r.Name))
                     .OrderBy(g => g.Key switch { CatalogServer.GlobalScope => 0, null => 9, _ => 1 })
                     .ThenBy(g => g.Key, StringComparer.Ordinal))
        {
            Rows.Add(ServerRowViewModel.Header(GroupHeading(group.Key)));
            foreach (var row in group.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase))
            {
                Rows.Add(new ServerRowViewModel(row, Columns));
            }
        }
    }

    /// <summary>Shows a server's detail, e.g. from the overview.</summary>
    public void Select(string name, int tab = 0)
    {
        IsMatrix = false;
        Search = string.Empty;
        OnlyProblems = false;
        Selected = Items.FirstOrDefault(i => i.IsServer && i.Name == name);
        DetailTab = tab;
    }

    private void LoadDetail(string? name)
    {
        AgentRows.Clear();
        TestText = TestHint = string.Empty;
        var row = name is null ? null : _matrix.FirstOrDefault(r => r.Name == name);
        if (row is null)
        {
            HasDetail = false;
            DetailTitle = string.Empty;
            return;
        }
        var entry = EntryOf(row.Name);
        HasDetail = true;
        InCatalog = entry is not null;
        DetailTitle = row.Name;
        DetailSubtitle = entry is null ? L.NotInCatalog : $"{L.Group}: {L.GroupTitle(entry.Scope)}";
        Editor.Load(entry, row.Reference, ScopeNames());
        FillAgentRows(row, entry);
        if (shell.TestResults.TryGetValue(row.Name, out var result))
        {
            ShowTest(result);
        }
    }

    private List<string> ScopeNames() => (shell.Service.Catalog?.Scopes() ?? [CatalogServer.GlobalScope]).ToList();

    private void FillAgentRows(MatrixRow row, CatalogServer? entry)
    {
        for (var i = 0; i < row.Cells.Count && i < shell.Snapshots.Count; i++)
        {
            var cell = row.Cells[i];
            var agent = shell.Snapshots[i].Agent;
            var conflict = shell.Plans.FirstOrDefault(p => p.Target == agent.Id)?.Conflicts.FirstOrDefault(c => c.Name == row.Name);
            var change = shell.Plans.FirstOrDefault(p => p.Target == agent.Id)?.Changes.FirstOrDefault(c => c.Name == row.Name);
            var overwriting = shell.Overwrite.Contains(KeelService.OverwriteKey(agent.Id, row.Name));
            var expected = conflict?.CatalogVersion ?? change?.After;
            var differences = cell.Server is not null && expected is not null ? string.Join('\n', ServerDiff.Describe(cell.Server, expected)) : string.Empty;
            var reason = entry is null ? string.Empty : L.Reason(shell.Service.Assignment(entry, agent), entry.Scope);
            if (conflict is not null)
            {
                reason = L.ConflictReason(conflict.Kind);
            }
            else if (cell.State == CellState.Differs && entry?.Server.OAuthClient is not null && cell.Server?.OAuthClient is null
                     && agent.Format.Capabilities.PreRegisteredOAuthClient)
            {
                reason = L.NoClientInAgent;
            }
            AgentRows.Add(new ServerAgentRow
            {
                AgentId = agent.Id,
                AgentName = agent.DisplayName,
                StateText = overwriting ? L.WillOverwrite : L.StateText(cell.State),
                StateTip = L.StateTip(cell.State),
                Tone = Tints.For(cell.State),
                Reason = reason,
                Summary = cell.Server is null ? string.Empty : ServerDiff.Summarize(cell.Server),
                Differences = differences,
                CanTurnOn = entry is not null && !entry.AppliesTo(agent.Id) && cell.State != CellState.Unsupported,
                CanTurnOff = entry is not null && entry.AppliesTo(agent.Id) && cell.State is not (CellState.Unsupported or CellState.Projects),
                CanAdopt = cell.Server is not null && (entry is null || cell.State is CellState.Differs or CellState.Disabled),
                CanOverwrite = conflict is not null && !overwriting,
                Overwriting = overwriting,
            });
        }
    }

    [RelayCommand]
    private static void ToggleDifferences(ServerAgentRow row) => row.ShowDifferences = !row.ShowDifferences;

    [RelayCommand]
    private void AskNew() => shell.Ask(new DialogViewModel
    {
        Title = L.NewServerTitle,
        Message = L.NewServerText,
        ConfirmText = null,
        Choices =
        [
            new DialogChoice(L.KindProgram, L.KindProgramTip, () => StartNew(false)),
            new DialogChoice(L.KindRemote, L.KindRemoteTip, () => StartNew(true)),
        ],
        Code = null,
    });

    private void StartNew(bool remote)
    {
        IsMatrix = false;
        _loading = true;
        Selected = null;
        _loading = false;
        AgentRows.Clear();
        Editor.LoadBlank(remote, ScopeNames());
        HasDetail = true;
        InCatalog = false;
        DetailTitle = L.NewServerTitle;
        DetailSubtitle = L.KindFromAgent;
        DetailTab = 0;
    }

    [RelayCommand]
    private void Save()
    {
        if (shell.Service.Catalog is not { } store)
        {
            shell.Notify(L.NoCatalog, true);
            return;
        }
        if (Editor.Validate() is { } problem)
        {
            shell.Notify(problem, true);
            return;
        }
        var vault = shell.Vault is { Exists: true } v && SafeUnlocked(v) ? v : null;
        if (Editor.NeedsVault && vault is null)
        {
            shell.Notify(L.VaultNeeded, true);
            return;
        }
        var name = Editor.Name.Trim();
        if ((Editor.Original is null || Editor.Original.Name != name) && store.ScopeOf(name) is { } taken)
        {
            shell.Notify(L.NameTaken(name, taken), true);
            return;
        }
        shell.Try(() =>
        {
            var entry = Editor.Build(vault);
            shell.SaveEntry(entry, Editor.Original);
            shell.Notify(L.Saved(entry.Name));
            Select(entry.Name);
        });
    }

    /// <summary>A server from the Add page, opened in the full editor before it is saved.</summary>
    public void EditDraft(McpServer server, string scope)
    {
        StartNew(server.Transport != McpTransport.Stdio);
        Editor.Load(null, server, ScopeNames(), scope);
    }

    [RelayCommand]
    private void Duplicate()
    {
        if (Editor.Original is not { } entry)
        {
            return;
        }
        var copy = entry with { Server = entry.Server with { Name = entry.Name + "-copy" } };
        StartNew(false);
        Editor.Load(null, copy.Server, ScopeNames(), entry.Scope);
    }

    [RelayCommand]
    private void ShowFile()
    {
        if (Editor.Original is { } entry && shell.Service.Catalog is { } store)
        {
            Launcher.Reveal(store.PathOf(entry));
        }
    }

    [RelayCommand]
    private void AskDelete() => AskDelete(Editor.Original);

    private void AskDelete(CatalogServer? entry)
    {
        if (entry is null || shell.Service.Catalog is not { } store)
        {
            return;
        }
        var row = _matrix.FirstOrDefault(r => r.Name == entry.Name);
        var agents = row is null ? string.Empty : string.Join(", ", row.Cells
            .Where(c => c.Server is not null && c.State is CellState.Match or CellState.Differs or CellState.Disabled)
            .Select(c => shell.Snapshots.First(s => s.Agent.Id == c.AgentId).Agent.DisplayName));
        shell.Ask(new DialogViewModel
        {
            Title = L.DeleteServerTitle(entry.Name),
            Message = L.DeleteServerText(agents),
            ConfirmText = L.Delete.TrimEnd('…'),
            IsDanger = true,
            OnConfirm = _ =>
            {
                store.Delete(entry, shell.BackupFolder());
                Selected = null;
                shell.Notify(L.Deleted(entry.Name));
                shell.Refresh();
                return null;
            },
        });
    }

    /// <summary>Two servers that look alike, side by side, with a way to delete one.</summary>
    public void Compare(DuplicatePair pair)
    {
        shell.ShowPage(this);
        shell.Ask(new DialogViewModel
        {
            Title = L.IssueDuplicate(pair.First.Name, pair.Second.Name),
            Message = $"{pair.First.Name} ({L.GroupTitle(pair.First.Scope)})\n{ServerDiff.Summarize(pair.First.Server)}\n\n"
                + $"{pair.Second.Name} ({L.GroupTitle(pair.Second.Scope)})\n{ServerDiff.Summarize(pair.Second.Server)}",
            CancelText = L.Close,
            Choices =
            [
                new DialogChoice(L.DeleteNamed(pair.First.Name), string.Empty, () => AskDelete(pair.First)),
                new DialogChoice(L.DeleteNamed(pair.Second.Name), string.Empty, () => AskDelete(pair.Second)),
            ],
        });
    }

    [RelayCommand]
    private void TurnOn(ServerAgentRow row) => SetAgent(row.AgentId, true);

    [RelayCommand]
    private void TurnOff(ServerAgentRow row) => SetAgent(row.AgentId, false);

    private void SetAgent(string agentId, bool on)
    {
        if (EntryOf(DetailTitle) is not { } entry)
        {
            return;
        }
        Switch(entry, agentId, on);
    }

    private void Switch(CatalogServer entry, string agentId, bool on)
    {
        var exclude = entry.Exclude.Where(a => a != agentId).ToList();
        var include = entry.Include.ToList();
        if (on)
        {
            if (include.Count > 0 && !include.Contains(agentId))
            {
                include.Add(agentId);
            }
        }
        else
        {
            exclude.Add(agentId);
        }
        var agentName = shell.Snapshots.FirstOrDefault(s => s.Agent.Id == agentId)?.Agent.DisplayName ?? agentId;
        shell.SaveEntry(entry with { Exclude = exclude, Include = include }, entry);
        shell.Notify(on ? L.TurnedOn(entry.Name, agentName) : L.TurnedOff(entry.Name, agentName));
    }

    /// <summary>A click in the matrix switches the server for that agent.</summary>
    [RelayCommand]
    private void ToggleCell(CellViewModel cell)
    {
        if (!cell.CanToggle)
        {
            return;
        }
        if (EntryOf(cell.Row.Name) is not { } entry)
        {
            Select(cell.Row.Name, 1);
            return;
        }
        Switch(entry, cell.Agent.Id, !entry.AppliesTo(cell.Agent.Id));
    }

    /// <summary>Drag and drop of a server onto an agent column in the matrix.</summary>
    public void IncludeServer(string name, string agentId)
    {
        if (EntryOf(name) is { } entry && !entry.AppliesTo(agentId))
        {
            Switch(entry, agentId, true);
        }
    }

    [RelayCommand]
    private void Adopt(ServerAgentRow row)
    {
        var snapshot = shell.Snapshots.First(s => s.Agent.Id == row.AgentId);
        var before = EntryOf(DetailTitle);
        var name = DetailTitle;
        var sink = shell.Vault is { Exists: true } vault && SafeUnlocked(vault) ? vault.Sink() : null;
        shell.Try(() =>
        {
            var after = shell.Service.Adopt(snapshot, name, sink);
            if (before is null)
            {
                // Taken from one agent: only the agents that already have it keep getting it.
                var without = shell.Snapshots.Where(s => s.Servers.All(x => x.Name != name)).Select(s => s.Agent.Id).ToList();
                var narrowed = after with { Exclude = without };
                shell.Service.Catalog!.Save(narrowed);
                shell.Service.Baseline(shell.Snapshots, shell.Service.LoadCatalog());
                after = narrowed;
            }
            shell.Remember(before, after);
            shell.Notify(L.TookIntoCatalog(name, row.AgentName));
            shell.Refresh();
        });
    }

    [RelayCommand]
    private void OverwriteAgent(ServerAgentRow row)
    {
        shell.Overwrite.Add(KeelService.OverwriteKey(row.AgentId, DetailTitle));
        shell.Preview();
        Refresh();
    }

    [RelayCommand]
    private async Task Test()
    {
        var entry = EntryOf(DetailTitle);
        var server = entry?.Server ?? _matrix.FirstOrDefault(r => r.Name == DetailTitle)?.Reference;
        if (server is null)
        {
            return;
        }
        Testing = true;
        TestText = L.Testing;
        TestHint = string.Empty;
        var vault = shell.Vault is { Exists: true } v && SafeUnlocked(v) ? v : null;
        Func<Core.Mcp.McpServer, Core.Mcp.McpServer>? resolve = vault is null ? null : vault.Resolve;
        var result = await Task.Run(() => McpDoctor.CheckAsync(server, TimeSpan.FromSeconds(30), CancellationToken.None, resolve));
        shell.TestResults[server.Name] = result;
        Testing = false;
        ShowTest(result);
        FillList();
    }

    private void ShowTest(DoctorResult result)
    {
        TestText = result.Ok
            ? L.TestOk(result.ToolCount, result.ToolTokens, result.Duration.TotalMilliseconds)
            : $"{result.Status}: {result.Error}";
        TestHint = result.Ok ? string.Empty : L.TestHint(result.Status);
    }

    private static bool SafeUnlocked(Core.Vault.VaultService vault)
    {
        try
        {
            return vault.IsUnlocked;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
}
