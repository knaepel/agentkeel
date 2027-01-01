using System.Collections.ObjectModel;
using AgentKeel.Core;
using AgentKeel.Core.Agents;
using AgentKeel.Core.Catalog;
using AgentKeel.Core.Chats;
using AgentKeel.Core.Doctor;
using AgentKeel.Core.Skills;
using AgentKeel.Core.Sync;
using AgentKeel.Core.Vault;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AgentKeel.App.ViewModels;

/// <summary>A page in the sidebar.</summary>
public interface IPage
{
    void Refresh();
}

public sealed partial class NavItem(string title, IPage page) : ObservableObject
{
    [ObservableProperty] private string _badge = string.Empty;

    public string Title { get; } = title;

    public IPage Page { get; } = page;

    public bool HasBadge => Badge.Length > 0;

    partial void OnBadgeChanged(string value) => OnPropertyChanged(nameof(HasBadge));
}

/// <summary>
/// The window: navigation, the shared state every page reads (agents, catalog, pending changes),
/// the changes bar, notices and dialogs. Pages change the catalog through it so undo and the bar stay right.
/// </summary>
public sealed partial class MainWindowViewModel : ObservableObject
{
    private (CatalogServer? Before, CatalogServer After)? _undo;

    [ObservableProperty] private NavItem? _selectedNav;
    [ObservableProperty] private IPage? _currentPage;
    [ObservableProperty] private string _notice = string.Empty;
    [ObservableProperty] private bool _noticeIsError;
    [ObservableProperty] private DialogViewModel? _dialog;
    [ObservableProperty] private string _pendingText = L.NothingPending;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsUpToDate))]
    private bool _hasPending;
    [ObservableProperty] private bool _canUndo;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsUpToDate))]
    private bool _hasCatalog;

    public MainWindowViewModel(KeelService service)
    {
        Service = service;
        Overview = new OverviewViewModel(this);
        Servers = new ServersViewModel(this);
        Skills = new SkillsViewModel(this);
        Agents = new AgentsViewModel(this);
        Secrets = new SecretsViewModel(this);
        Chats = new ChatsViewModel(new ChatHandoffs(service.Env));
        Settings = new SettingsViewModel(this);
        Changes = new ChangesViewModel(this);
        Library = new LibraryViewModel(this);

        Nav.Add(new NavItem(L.NavOverview, Overview));
        Nav.Add(new NavItem(L.NavServers, Servers));
        Nav.Add(new NavItem(L.NavSkills, Skills));
        Nav.Add(new NavItem(L.NavLibrary, Library));
        Nav.Add(new NavItem(L.NavAgents, Agents));
        Nav.Add(new NavItem(L.NavSecrets, Secrets));
        Nav.Add(new NavItem(L.NavChats, new ChatsPage(Chats)));
        Lower.Add(new NavItem(L.NavSettings, Settings));

        Refresh();
        SelectedNav = Nav[0];
    }

    public KeelService Service { get; }

    public ObservableCollection<NavItem> Nav { get; } = [];

    public ObservableCollection<NavItem> Lower { get; } = [];

    public OverviewViewModel Overview { get; }

    public ServersViewModel Servers { get; }

    public SkillsViewModel Skills { get; }

    public AgentsViewModel Agents { get; }

    public SecretsViewModel Secrets { get; }

    public ChatsViewModel Chats { get; }

    public SettingsViewModel Settings { get; }

    public ChangesViewModel Changes { get; }

    public LibraryViewModel Library { get; }

    /// <summary>Every agent whose file exists, synced or not.</summary>
    public IReadOnlyList<AgentSnapshot> AllSnapshots { get; private set; } = [];

    /// <summary>The agents AgentKeel writes to, in column order.</summary>
    public IReadOnlyList<AgentSnapshot> Snapshots { get; private set; } = [];

    public CatalogLoadResult Catalog { get; private set; } = new([], [], []);

    public IReadOnlyList<AgentPlan> Plans { get; private set; } = [];

    public SkillLinker? Linker { get; private set; }

    public SkillPlan? SkillPlan { get; private set; }

    /// <summary>Conflicts the user chose to overwrite with the catalog, as <see cref="KeelService.OverwriteKey"/> values.</summary>
    public HashSet<string> Overwrite { get; } = new(StringComparer.Ordinal);

    /// <summary>The last test result per server, from the overview or a server's Test tab.</summary>
    public Dictionary<string, DoctorResult> TestResults { get; } = new(StringComparer.Ordinal);

    public VaultService? Vault => VaultService.For(Service);

    /// <summary>The changes bar shows its check mark only for a catalog with nothing left to write.</summary>
    public bool IsUpToDate => HasCatalog && !HasPending;

    /// <summary>Set by the window: shows a folder picker and returns the chosen path.</summary>
    public Func<string, Task<string?>>? PickFolder { get; set; }

    /// <summary>Set by the app: ends AgentKeel, tray icon included.</summary>
    public Action? Quit { get; set; }

    /// <summary>Raised after every refresh, so the app can follow a changed catalog or group folder.</summary>
    public event Action? Refreshed;

    public string BackupFolder() => Path.Combine(Service.Paths.BackupDirectory,
        DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture));

    partial void OnSelectedNavChanged(NavItem? value)
    {
        if (value is not null)
        {
            Show(value.Page);
        }
    }

    public void Show(IPage page)
    {
        CurrentPage = page;
        page.Refresh();
        if (page is ChatsPage chats)
        {
            chats.Chats.Open();
        }
    }

    public void ShowPage(IPage page)
    {
        var item = Nav.Concat(Lower).FirstOrDefault(n => n.Page == page);
        if (item is not null)
        {
            SelectedNav = item;
        }
        else
        {
            SelectedNav = null;
            Show(page);
        }
    }

    /// <summary>Reads everything again: agents, catalog, pending changes. Pages refresh from it.</summary>
    [RelayCommand]
    public void Refresh()
    {
        var all = KeelService.Scan();
        AllSnapshots = all.Where(s => s.Detected.Installed).ToList();
        Snapshots = AllSnapshots.Where(s => Service.Syncs(s.Agent)).ToList();
        Catalog = Service.LoadCatalog();
        HasCatalog = Service.Catalog is not null;
        Linker = Service.Settings.CatalogPath is { } path
            ? new SkillLinker(Service.Env, Service.Paths, path, Service.Settings.Workspaces, Service.Settings.DisabledAgents)
            : null;
        Preview();
        CurrentPage?.Refresh();
        Nav[0].Badge = Overview.CountIssues() is var issues and > 0 ? issues.ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty;
        Refreshed?.Invoke();
    }

    /// <summary>Plans the agent files and skill links again and updates the changes bar.</summary>
    public void Preview()
    {
        if (!HasCatalog)
        {
            Plans = [];
            SkillPlan = null;
            HasPending = false;
            PendingText = L.NoCatalog;
            return;
        }
        Plans = Service.Plan(KeelService.Scan(), Catalog, overwrite: Overwrite);
        SkillPlan = Linker?.Plan();
        var changes = Plans.Sum(p => p.Changes.Count) + (SkillPlan?.Actions.Count ?? 0);
        var conflicts = Plans.Sum(p => p.Conflicts.Count);
        // A skill plan with errors changes nothing at all, so it must not read as "up to date".
        var skillErrors = SkillPlan?.Errors ?? [];
        HasPending = changes + conflicts + skillErrors.Count > 0;
        PendingText = skillErrors.Count > 0 ? L.SkillsBlocked(skillErrors[0])
            : HasPending ? L.Pending(changes, conflicts)
            : L.NothingPending;
    }

    /// <summary>Writes the catalog into every agent and links the skills.</summary>
    [RelayCommand]
    public void Apply()
    {
        if (!HasCatalog)
        {
            return;
        }
        Preview();
        var result = Service.Apply(Plans, Catalog, overwrite: Overwrite);
        var errors = result.Errors.ToList();
        // Writing project files can touch .git/info/exclude, so the skill links are planned again right before writing.
        if (Linker is { } linker && linker.Plan() is { HasChanges: true } plan)
        {
            errors.AddRange(linker.Apply(plan).Errors);
        }
        Overwrite.Clear();
        _undo = null;
        CanUndo = false;
        var backups = result.Backups.Count > 0 ? Path.GetDirectoryName(result.Backups[0]) : null;
        Notify(errors.Count == 0 ? L.Wrote(result.Written.Count, backups) : L.WroteWithErrors(result.Written.Count, string.Join("; ", errors)), errors.Count > 0);
        Refresh();
    }

    /// <summary>Links skills and project servers into new repositories (tray watcher), without other changes.</summary>
    public void ApplySkillLinks()
    {
        if (Linker is { } linker)
        {
            linker.Apply(linker.Plan());
        }
    }

    [RelayCommand]
    private void Review() => ShowPage(Changes);

    /// <summary>Saves a catalog entry and remembers it for a one-step undo.</summary>
    public void SaveEntry(CatalogServer after, CatalogServer? before)
    {
        Service.Catalog!.Save(after, before);
        Remember(before, after);
        Refresh();
    }

    /// <summary>Remembers the last catalog change so the changes bar can undo it.</summary>
    public void Remember(CatalogServer? before, CatalogServer after)
    {
        _undo = (before, after);
        CanUndo = true;
    }

    [RelayCommand]
    private void Undo()
    {
        if (_undo is not { } undo || Service.Catalog is not { } store)
        {
            return;
        }
        if (undo.Before is null)
        {
            store.Delete(undo.After);
        }
        else
        {
            store.Save(undo.Before, undo.After);
        }
        _undo = null;
        CanUndo = false;
        Notify(L.Undone);
        Refresh();
    }

    public void Notify(string text, bool error = false)
    {
        Notice = text;
        NoticeIsError = error;
    }

    [RelayCommand]
    private void CloseNotice() => Notice = string.Empty;

    public void Ask(DialogViewModel dialog) => Dialog = dialog;

    [RelayCommand]
    private void ConfirmDialog()
    {
        if (Dialog is not { } dialog)
        {
            return;
        }
        string? error;
        try
        {
            error = dialog.OnConfirm(dialog);
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException or ArgumentException or System.Security.Cryptography.CryptographicException)
        {
            error = e.Message;
        }
        if (error is null)
        {
            if (Dialog == dialog)
            {
                Dialog = null;
            }
        }
        else
        {
            dialog.Error = error;
        }
    }

    [RelayCommand]
    private void CancelDialog() => Dialog = null;

    [RelayCommand]
    private void Choose(DialogChoice choice)
    {
        Dialog = null;
        choice.Run();
    }

    /// <summary>Runs an action that may fail for reasons the user can fix, and shows the reason.</summary>
    public bool Try(Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            Notify(e.Message, error: true);
            return false;
        }
    }
}

/// <summary>Wraps the chats view model as a page.</summary>
public sealed class ChatsPage(ChatsViewModel chats) : IPage
{
    public ChatsViewModel Chats { get; } = chats;

    public void Refresh()
    {
    }
}
